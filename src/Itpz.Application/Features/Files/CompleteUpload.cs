using FluentValidation;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Audit;
using Itpz.Application.Common.Files;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Application.Common.Validation;
using Itpz.Application.Features.Workspaces;
using Itpz.Domain.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Files;

public sealed record CompleteUploadCommand(Guid WorkspaceId, Guid FileId);

/// <summary>Завершение загрузки: все части на месте, файл собирается в хранилище, CRC32 фиксируется.</summary>
public sealed class CompleteUploadHandler(IAppDbContext db, WorkspaceAccess access, IFileStorage storage, FileStore files, AuditLog audit)
    : ICommandHandler<CompleteUploadCommand, FileResponse, Error>
{
    public async Task<Result<FileResponse, Error>> Handle(CompleteUploadCommand command, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(command.WorkspaceId, WorkspaceAccessLevel.Edit, cancellationToken)).Failed(out var project, out Result<FileResponse, Error> failure))
        {
            return failure;
        }

        if ((await files.FindAsync(project.Id, command.FileId, cancellationToken, withParts: true)).Failed(out var file, out failure))
        {
            return failure;
        }

        if (file.Status != FileStatus.Uploading || file.UploadId is null)
        {
            return await files.ResponseAsync(file.Id, cancellationToken);
        }

        var parts = file.Parts.OrderBy(part => part.PartNumber).ToList();
        var total = FileStore.TotalParts(file.Size);

        if (parts.Count != total)
        {
            return ValidationFailed.For("parts", $"Загружено частей: {parts.Count} из {total}. Продолжите загрузку с части {parts.Count + 1}.");
        }

        await storage.CompleteUploadAsync(file.StorageKey, file.UploadId, [.. parts.Select(part => (part.PartNumber, part.ETag))], cancellationToken);

        file.Checksum = Crc32.Format(parts[^1].IncrementalCrc);
        file.Status = FileStatus.Unlinked;
        file.UploadId = null;
        db.FileParts.RemoveRange(parts);
        audit.Write(AuditEventType.FileUploaded, "Загружен файл", FileNames.Combine(file.RelativePath, file.Name), project.Name);
        await db.SaveChangesAsync(cancellationToken);

        return await files.ResponseAsync(file.Id, cancellationToken);
    }
}

internal sealed class CompleteUploadEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapPost("/workspaces/{id:guid}/files/{fileId:guid}/complete", (Guid id, Guid fileId, CompleteUploadHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new CompleteUploadCommand(id, fileId), cancellationToken).ToHttp())
        .RequireAuthorization()
        .WithTags("Файлы")
        .WithSummary("Завершить загрузку файла");
}
