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

public sealed record AddSignatureCommand(Guid WorkspaceId, Guid FileId, string Name, ReadOnlyMemory<byte> Content);

/// <summary>Открепленная электронная подпись файла (обычно .sig). Подписей у файла может быть несколько.</summary>
public sealed class AddSignatureHandler(IAppDbContext db, WorkspaceAccess access, IFileStorage storage, FileStore files, AuditLog audit)
    : ICommandHandler<AddSignatureCommand, FileResponse, Error>
{
    public async Task<Result<FileResponse, Error>> Handle(AddSignatureCommand command, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(command.WorkspaceId, WorkspaceAccessLevel.Edit, cancellationToken)).Failed(out var project, out Result<FileResponse, Error> failure))
        {
            return failure;
        }

        if ((await files.FindAsync(project.Id, command.FileId, cancellationToken, withSignatures: true)).Failed(out var file, out failure))
        {
            return failure;
        }

        if (file.Status == FileStatus.Uploading)
        {
            return FileErrors.StillUploading;
        }

        if (file.Signatures.Any(signature => signature.Name == command.Name))
        {
            return FileErrors.SignatureTaken(command.Name);
        }

        var signatureId = Guid.CreateVersion7();
        var signature = new FileSignature
        {
            Id = signatureId,
            FileId = file.Id,
            Name = command.Name,
            Size = command.Content.Length,
            Checksum = Crc32.Format(Crc32.Append(0, command.Content.Span)),
            StorageKey = FileStore.SignatureKey(project.Id, file.Id, signatureId),
        };

        await storage.PutAsync(signature.StorageKey, command.Content, cancellationToken);
        db.FileSignatures.Add(signature);
        audit.Write(AuditEventType.FileChanged, "Добавлена подпись", FileNames.Combine(file.RelativePath, command.Name), project.Name);
        await db.SaveChangesAsync(cancellationToken);

        return await files.ResponseAsync(file.Id, cancellationToken);
    }
}

public sealed record DeleteSignatureCommand(Guid WorkspaceId, Guid FileId, Guid SignatureId);

public sealed class DeleteSignatureHandler(IAppDbContext db, WorkspaceAccess access, IFileStorage storage, FileStore files, AuditLog audit, ILogger<DeleteSignatureHandler> logger)
    : ICommandHandler<DeleteSignatureCommand, FileResponse, Error>
{
    public async Task<Result<FileResponse, Error>> Handle(DeleteSignatureCommand command, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(command.WorkspaceId, WorkspaceAccessLevel.Edit, cancellationToken)).Failed(out var project, out Result<FileResponse, Error> failure))
        {
            return failure;
        }

        if ((await files.FindAsync(project.Id, command.FileId, cancellationToken)).Failed(out var file, out failure))
        {
            return failure;
        }

        if (await db.FileSignatures.FirstOrDefaultAsync(signature => signature.Id == command.SignatureId && signature.FileId == file.Id, cancellationToken) is not { } signature)
        {
            return FileErrors.SignatureNotFound;
        }

        db.FileSignatures.Remove(signature);
        audit.Write(AuditEventType.FileChanged, "Удалена подпись", FileNames.Combine(file.RelativePath, signature.Name), project.Name);
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            await storage.DeleteAsync([signature.StorageKey], CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Не удалось удалить подпись {Key} из хранилища", signature.StorageKey);
        }

        return await files.ResponseAsync(file.Id, cancellationToken);
    }
}

internal sealed class SignatureEndpoints : IEndpoint
{
    public void Map(IEndpointRouteBuilder api)
    {
        api.MapPost("/workspaces/{id:guid}/files/{fileId:guid}/signatures", async (Guid id, Guid fileId, IFormFile signature, AddSignatureHandler handler, CancellationToken cancellationToken) =>
            {
                if (!FileNames.IsValidName(signature.FileName) || signature.Length is 0 or > FileLimits.MaxSignatureSize)
                {
                    return ((Result<FileResponse, Error>)ValidationFailed.For("signature", "Нужен файл подписи до 1 МБ с допустимым именем")).ToHttp();
                }

                using var buffer = new MemoryStream((int)signature.Length);
                await signature.CopyToAsync(buffer, cancellationToken);

                return (await handler.Handle(new AddSignatureCommand(id, fileId, signature.FileName, buffer.ToArray()), cancellationToken)).ToHttp();
            })
            // Cookie входа с SameSite=Strict не уходят с чужих сайтов - отдельная защита формы не нужна.
            .DisableAntiforgery()
            .RequireAuthorization()
            .WithTags("Файлы")
            .WithSummary("Добавить подпись к файлу")
            .WithDescription("multipart/form-data, поле signature - файл открепленной подписи.");

        api.MapDelete("/workspaces/{id:guid}/files/{fileId:guid}/signatures/{signatureId:guid}", (Guid id, Guid fileId, Guid signatureId, DeleteSignatureHandler handler, CancellationToken cancellationToken) =>
                handler.Handle(new DeleteSignatureCommand(id, fileId, signatureId), cancellationToken).ToHttp())
            .RequireAuthorization()
            .WithTags("Файлы")
            .WithSummary("Удалить подпись файла");
    }
}
