using System.Xml.Linq;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Audit;
using Itpz.Application.Common.Results;
using Itpz.Application.Common.Schemas;
using Itpz.Application.Features.Checks;
using Itpz.Application.Features.Workspaces;
using Itpz.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Content;

/// <summary>
/// Изменение записки: применить правку к документу, сохранить, перепроверить и вернуть изменённый раздел.
/// При одновременном сохранении другим пользователем документ перечитывается и правка применяется заново
/// (сама правка отвечает за проверку отпечатка своего раздела).
/// </summary>
public sealed class NoteWriter(IAppDbContext db, WorkspaceAccess access, SchemaCatalog formats, CheckRunner checks, AuditLog audit, TimeProvider time)
{
    private const int Attempts = 3;

    /// <summary>Повторные сохранения того же раздела в течение этого времени - одна строка журнала.</summary>
    private static readonly TimeSpan AuditWindow = TimeSpan.FromMinutes(15);

    /// <param name="change">Правка документа; возвращает изменённый раздел или ошибку (документ тогда не сохраняется).</param>
    /// <param name="auditTitle">Действие для журнала событий.</param>
    public async Task<Result<ContentNodeResponse, Error>> WriteAsync(
        Guid workspaceId,
        Func<Project, XDocument, SchemaModel, Result<XElement, Error>> change,
        string auditTitle,
        CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(workspaceId, WorkspaceAccessLevel.Edit, cancellationToken, withNote: true)).Failed(out var project, out Result<ContentNodeResponse, Error> failure))
        {
            return failure;
        }

        var format = await formats.GetAsync(project.SchemaVersionId, cancellationToken)
            ?? throw new InvalidOperationException($"Нет версии формата {project.SchemaVersionId}");

        for (var attempt = 1; ; attempt++)
        {
            var document = NoteXml.Parse(project.Note.Content);

            if (change(project, document, format).Failed(out var element, out failure))
            {
                return failure;
            }

            var now = time.GetUtcNow();
            project.Note.Content = NoteXml.Serialize(document);
            project.Note.UpdatedAt = now;
            project.UpdatedAt = now;

            if (attempt == 1)
            {
                var section = NoteXml.PathOf(element);
                var label = section.Count(symbol => symbol == '/') <= 1 ? "Общие сведения" : format.Find(section)?.Label ?? section;
                await audit.WriteOnceAsync(AuditEventType.NoteChanged, auditTitle, project.Name, label, AuditWindow, cancellationToken);
            }

            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException exception) when (attempt < Attempts)
            {
                foreach (var entry in exception.Entries)
                {
                    await entry.ReloadAsync(cancellationToken);
                }

                continue;
            }
            catch (DbUpdateConcurrencyException)
            {
                return ContentErrors.TooBusy;
            }

            // Ошибки и состояние файлов всегда соответствуют текущему содержимому (перепроверка - миллисекунды).
            await checks.RefreshAsync(project, document, format, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);

            var path = NoteXml.PathOf(element);
            var problems = await ContentProblems.UnderAsync(db, project.Id, path, cancellationToken);

            return ContentNodeResponse.From(element, format.Find(path), canEdit: true, problems);
        }
    }
}
