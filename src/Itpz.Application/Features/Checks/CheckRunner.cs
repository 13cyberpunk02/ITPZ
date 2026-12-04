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
        var problems = NoteChecker.Check(document, format);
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
}
