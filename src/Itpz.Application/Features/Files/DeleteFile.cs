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
using Microsoft.Extensions.Logging;

namespace Itpz.Application.Features.Files;

public sealed record DeleteFileCommand(Guid WorkspaceId, Guid FileId);

/// <summary>Удаление файла с подписями. Файл, указанный в записке, удалить нельзя.</summary>
public sealed class DeleteFileHandler(IAppDbContext db, WorkspaceAccess access, IFileStorage storage, FileStore files, AuditLog audit, ILogger<DeleteFileHandler> logger)
    : ICommandHandler<DeleteFileCommand, Success, Error>
{
    public async Task<Result<Success, Error>> Handle(DeleteFileCommand command, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(command.WorkspaceId, WorkspaceAccessLevel.Edit, cancellationToken)).Failed(out var project, out Result<Success, Error> failure))
        {
            return failure;
        }

        if ((await files.FindAsync(project.Id, command.FileId, cancellationToken, withSignatures: true)).Failed(out var file, out failure))
        {
            return failure;
        }

        if (file.Status == FileStatus.Linked)
        {
            return FileErrors.InUse;
        }

        db.ProjectFiles.Remove(file);
        audit.Write(AuditEventType.FileDeleted, "Удалён файл", FileNames.Combine(file.RelativePath, file.Name), project.Name);
        await db.SaveChangesAsync(cancellationToken);

        // Содержимое удаляется после записи в базу: «осиротевший» объект безопаснее, чем ссылка на пропавший файл.
        try
        {
            if (file.UploadId is { } uploadId)
            {
                await storage.AbortUploadAsync(file.StorageKey, uploadId, CancellationToken.None);
            }

            await storage.DeleteAsync([file.StorageKey, .. file.Signatures.Select(signature => signature.StorageKey)], CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Не удалось удалить содержимое файла {Key} из хранилища", file.StorageKey);
        }

        return Result.Success;
    }
}

internal sealed class DeleteFileEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapDelete("/workspaces/{id:guid}/files/{fileId:guid}", (Guid id, Guid fileId, DeleteFileHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new DeleteFileCommand(id, fileId), cancellationToken).ToHttp())
        .RequireAuthorization()
        .WithTags("Файлы")
        .WithSummary("Удалить файл");
}
