using FluentValidation;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Audit;
using Itpz.Application.Common.Files;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Application.Common.Text;
using Itpz.Application.Common.Validation;
using Itpz.Application.Features.Workspaces;
using Itpz.Domain.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Files;

public sealed record UploadPartCommand(Guid WorkspaceId, Guid FileId, int PartNumber, ReadOnlyMemory<byte> Content);

/// <summary>
/// Часть файла. Части идут по порядку: так CRC32 продолжается от предыдущей части без перечитывания файла.
/// Повтор уже принятой части (после обрыва связи) не ошибка.
/// </summary>
public sealed class UploadPartHandler(IAppDbContext db, WorkspaceAccess access, IFileStorage storage, FileStore files)
    : ICommandHandler<UploadPartCommand, UploadStateResponse, Error>
{
    public async Task<Result<UploadStateResponse, Error>> Handle(UploadPartCommand command, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(command.WorkspaceId, WorkspaceAccessLevel.Edit, cancellationToken)).Failed(out var project, out Result<UploadStateResponse, Error> failure))
        {
            return failure;
        }

        if ((await files.FindAsync(project.Id, command.FileId, cancellationToken)).Failed(out var file, out failure))
        {
            return failure;
        }

        if (file.Status != FileStatus.Uploading || file.UploadId is null)
        {
            return FileErrors.NotUploading;
        }

        var previous = await db.FileParts
            .Where(part => part.FileId == file.Id)
            .OrderByDescending(part => part.PartNumber)
            .Select(part => new { part.PartNumber, part.IncrementalCrc })
            .FirstOrDefaultAsync(cancellationToken);
        var expectedNumber = (previous?.PartNumber ?? 0) + 1;

        if (command.PartNumber < expectedNumber)
        {
            return await files.UploadStateAsync(file, cancellationToken);
        }

        if (command.PartNumber > FileStore.TotalParts(file.Size))
        {
            return ValidationFailed.For("partNumber", $"У файла всего {Russian.Plural(FileStore.TotalParts(file.Size), "часть", "части", "частей")}");
        }

        if (command.PartNumber > expectedNumber)
        {
            return ValidationFailed.For("partNumber", $"Части передаются по порядку: ожидается часть {expectedNumber}");
        }

        var expectedSize = FileStore.ExpectedPartSize(file.Size, command.PartNumber);

        if (command.Content.Length != expectedSize)
        {
            return ValidationFailed.For("content", $"Часть {command.PartNumber} должна быть размером {expectedSize} байт, получено {command.Content.Length}");
        }

        var etag = await storage.UploadPartAsync(file.StorageKey, file.UploadId, command.PartNumber, command.Content, cancellationToken);

        db.FileParts.Add(new FilePart
        {
            FileId = file.Id,
            PartNumber = command.PartNumber,
            ETag = etag,
            Size = command.Content.Length,
            IncrementalCrc = Crc32.Append(previous?.IncrementalCrc ?? 0, command.Content.Span),
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Ту же часть одновременно приняли в другом запросе.
        }

        return await files.UploadStateAsync(file, cancellationToken);
    }
}

internal sealed class UploadPartEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapPut("/workspaces/{id:guid}/files/{fileId:guid}/parts/{number:int}", async (Guid id, Guid fileId, int number, HttpRequest request, UploadPartHandler handler, CancellationToken cancellationToken) =>
        {
            if (request.ContentLength is > FileLimits.PartSize)
            {
                return ((Result<UploadStateResponse, Error>)ValidationFailed.For("content", $"Часть не больше {FileLimits.PartSize} байт")).ToHttp();
            }

            var content = await ReadAsync(request.Body, cancellationToken);

            if (content is null)
            {
                return ((Result<UploadStateResponse, Error>)ValidationFailed.For("content", $"Часть не больше {FileLimits.PartSize} байт")).ToHttp();
            }

            return (await handler.Handle(new UploadPartCommand(id, fileId, number, content.Value), cancellationToken)).ToHttp();
        })
        .Accepts<byte[]>("application/octet-stream")
        .RequireAuthorization()
        .WithTags("Файлы")
        .WithSummary("Часть файла")
        .WithDescription("Тело запроса - байты части (application/octet-stream). Части по порядку с 1.");

    /// <returns>null - тело больше допустимого размера части.</returns>
    private static async Task<ReadOnlyMemory<byte>?> ReadAsync(Stream body, CancellationToken cancellationToken)
    {
        var buffer = new byte[FileLimits.PartSize + 1];
        var length = 0;

        while (true)
        {
            var read = await body.ReadAsync(buffer.AsMemory(length), cancellationToken);

            if (read == 0)
            {
                return buffer.AsMemory(0, length);
            }

            length += read;

            if (length > FileLimits.PartSize)
            {
                return null;
            }
        }
    }
}
