using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Audit;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Application.Common.Schemas;
using Itpz.Application.Common.Validation;
using Itpz.Application.Features.Workspaces;
using Itpz.Domain.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using System.Text;

namespace Itpz.Application.Features.Content;

public sealed record DownloadNoteQuery(Guid WorkspaceId);

public sealed class DownloadNoteHandler(IAppDbContext db, WorkspaceAccess access, AuditLog audit) : IQueryHandler<DownloadNoteQuery, FileDownload, Error>
{
    public async Task<Result<FileDownload, Error>> Handle(DownloadNoteQuery query, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(query.WorkspaceId, WorkspaceAccessLevel.Read, cancellationToken, withNote: true)).Failed(out var project, out Result<FileDownload, Error> failure))
        {
            return failure;
        }

        audit.Write(AuditEventType.Downloaded, "Скачан XML записки", project.Name);
        await db.SaveChangesAsync(cancellationToken);

        // PostgreSQL не хранит XML-объявление - выгружаемый файл получает его заново (с кодировкой UTF-8).
        var name = string.Concat((project.Code ?? project.Name).Select(symbol => Path.GetInvalidFileNameChars().Contains(symbol) ? '_' : symbol)).Trim();

        return new FileDownload($"{name}.xml", "application/xml", Encoding.UTF8.GetBytes(NoteXml.Serialize(NoteXml.Parse(project.Note.Content))));
    }
}

internal sealed class DownloadNoteEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapGet("/workspaces/{id:guid}/content/xml", (Guid id, DownloadNoteHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new DownloadNoteQuery(id), cancellationToken).ToFile())
        .RequireAuthorization()
        .WithTags("Записка")
        .WithSummary("Скачать XML записки");
}
