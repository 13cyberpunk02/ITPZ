using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Application.Common.Schemas;
using Itpz.Application.Features.Content;
using Itpz.Application.Features.Workspaces;
using Itpz.Domain.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using System.Xml.Linq;
using Itpz.Application.Features.Files;

namespace Itpz.Application.Features.Checks;

/// <param name="CheckedAt">Когда записка проверялась; null - ещё не проверялась.</param>
/// <param name="Total">Всего ошибок (в списке - не больше 500).</param>
public sealed record CheckReport(DateTimeOffset? CheckedAt, bool IsValid, int Total, IReadOnlyList<CheckProblem> Problems);

/// <summary>Проверка записки проекта и сохранение её результата.</summary>
public sealed class CheckRunner(IAppDbContext db, TimeProvider time)
{
    /// <summary>Перепроверяет записку и заменяет сохранённые ошибки (SaveChanges вызывает вызывающий).</summary>
    public async Task<CheckReport> RefreshAsync(Project project, XDocument document, SchemaModel format, CancellationToken cancellationToken)
    {
        var problems = NoteChecker.Check(document, format).Concat(await SyncFilesAsync(project, document, format, cancellationToken)).Take(NoteChecker.MaxProblems).ToList();
        var previous = await db.ValidationErrors.Where(error => error.ProjectId == project.Id).ToListAsync(cancellationToken);

        db.ValidationErrors.RemoveRange(previous);
        db.ValidationErrors.AddRange(problems.Select(problem => new ValidationError
        {
            ProjectId = project.Id,
            Path = problem.Path,
            Section = problem.Section,
            SectionLabel = problem.SectionLabel,
            Message = problem.Message,
        }));
        project.ValidatedAt = time.GetUtcNow();

        return new CheckReport(project.ValidatedAt, problems.Count == 0, problems.Count, problems);
    }

    /// <summary>
    /// Сверка записки с загруженными файлами: отмечает, какие файлы указаны в записке (их нельзя удалить),
    /// и возвращает ошибки для ссылок на отсутствующие файлы и устаревшие контрольные суммы.
    /// </summary>
    private async Task<IReadOnlyList<CheckProblem>> SyncFilesAsync(Project project, XDocument document, SchemaModel format, CancellationToken cancellationToken)
    {
        var files = await db.ProjectFiles.Include(file => file.Signatures).Where(file => file.ProjectId == project.Id).ToListAsync(cancellationToken);
        var byPath = files.Where(file => file.Status != FileStatus.Uploading).ToDictionary(file => (file.RelativePath, file.Name));
        var linked = new HashSet<Guid>();
        var problems = new List<CheckProblem>();

        void Add(XElement section, XElement place, string message) =>
            problems.Add(new CheckProblem(NoteXml.PathOf(place), NoteXml.PathOf(section), NoteChecker.SectionLabel(section, format), message));

        foreach (var reference in FileSections.References(document))
        {
            var name = reference.Element("FileName")!.Value.Trim();
            var folder = reference.Element("FileRelativePath")?.Value.Trim().Trim('/') ?? string.Empty;
            var checksum = reference.Element("FileChecksum")!.Value.Trim();

            if (name.Length == 0)
            {
                continue;
            }

            if (!byPath.TryGetValue((folder, name), out var file))
            {
                Add(reference, reference.Element("FileName")!, $"Файл «{FileNames.Combine(folder, name)}» не загружен в проект");
                continue;
            }

            linked.Add(file.Id);

            if (!string.Equals(file.Checksum, checksum, StringComparison.OrdinalIgnoreCase))
            {
                Add(reference, reference.Element("FileChecksum")!, $"Контрольная сумма {checksum} не совпадает с загруженным файлом ({file.Checksum}) - привяжите файл заново");
            }

            foreach (var sign in reference.Elements("SignFile"))
            {
                var signName = sign.Element("FileName")?.Value.Trim() ?? string.Empty;

                if (signName.Length > 0 && file.Signatures.All(signature => signature.Name != signName))
                {
                    Add(reference, sign, $"Подпись «{signName}» не загружена для файла «{file.Name}»");
                }
            }
        }

        foreach (var file in files.Where(file => file.Status != FileStatus.Uploading))
        {
            file.Status = linked.Contains(file.Id) ? FileStatus.Linked : FileStatus.Unlinked;
        }

        return problems;
    }
}
