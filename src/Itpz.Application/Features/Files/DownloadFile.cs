using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Audit;
using Itpz.Application.Common.Files;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Application.Features.Workspaces;
using Itpz.Domain.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Files;

public sealed record DownloadFileQuery(Guid WorkspaceId, Guid FileId, Guid? SignatureId = null);

/// <summary>Скачивание файла или его подписи потоком из хранилища.</summary>
public sealed class DownloadFileHandler(IAppDbContext db, WorkspaceAccess access, IFileStorage storage, FileStore files, AuditLog audit)
    : IQueryHandler<DownloadFileQuery, StoredFileDownload, Error>
{
    public async Task<Result<StoredFileDownload, Error>> Handle(DownloadFileQuery query, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(query.WorkspaceId, WorkspaceAccessLevel.Read, cancellationToken)).Failed(out var project, out Result<StoredFileDownload, Error> failure))
        {
            return failure;
        }

        if ((await files.FindAsync(project.Id, query.FileId, cancellationToken)).Failed(out var file, out failure))
        {
            return failure;
        }

        if (query.SignatureId is { } signatureId)
        {
            var signature = await db.FileSignatures.FirstOrDefaultAsync(candidate => candidate.Id == signatureId && candidate.FileId == file.Id, cancellationToken);

            if (signature is null)
            {
                return FileErrors.SignatureNotFound;
            }

            audit.Write(AuditEventType.Downloaded, "Скачана подпись", FileNames.Combine(file.RelativePath, signature.Name), project.Name);
            await db.SaveChangesAsync(cancellationToken);

            return new StoredFileDownload(signature.Name, "application/octet-stream", await storage.OpenReadAsync(signature.StorageKey, cancellationToken), signature.Size);
        }

        if (file.Status == FileStatus.Uploading)
        {
            return FileErrors.StillUploading;
        }

        audit.Write(AuditEventType.Downloaded, "Скачан файл", FileNames.Combine(file.RelativePath, file.Name), project.Name);
        await db.SaveChangesAsync(cancellationToken);

        return new StoredFileDownload(file.Name, "application/octet-stream", await storage.OpenReadAsync(file.StorageKey, cancellationToken), file.Size);
    }
}

internal sealed class DownloadFileEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api)
    {
        api.MapGet("/workspaces/{id:guid}/files/{fileId:guid}/content", (Guid id, Guid fileId, DownloadFileHandler handler, CancellationToken cancellationToken) =>
                handler.Handle(new DownloadFileQuery(id, fileId), cancellationToken).ToFile())
            .RequireAuthorization()
            .WithTags("Файлы")
            .WithSummary("Скачать файл");

        api.MapGet("/workspaces/{id:guid}/files/{fileId:guid}/signatures/{signatureId:guid}", (Guid id, Guid fileId, Guid signatureId, DownloadFileHandler handler, CancellationToken cancellationToken) =>
                handler.Handle(new DownloadFileQuery(id, fileId, signatureId), cancellationToken).ToFile())
            .RequireAuthorization()
            .WithTags("Файлы")
            .WithSummary("Скачать подпись файла");
    }
}
