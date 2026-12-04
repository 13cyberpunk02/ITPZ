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

/// <param name="Folder">Папка в итоговом архиве, например «ИИ/Геология»; пусто - корень.</param>
/// <param name="Size">Размер файла в байтах.</param>
public sealed record StartUploadRequest(string Name, string? Folder, long Size);

internal sealed class StartUploadValidator : AbstractValidator<StartUploadRequest>
{
    public StartUploadValidator()
    {
        RuleFor(request => request.Name).FileName().WithName("Имя файла");
        RuleFor(request => request.Folder).Folder().WithName("Папка");
        RuleFor(request => request.Size).InclusiveBetween(1, FileLimits.MaxFileSize)
            .WithMessage($"Размер файла - от 1 байта до {FileLimits.MaxFileSize / 1024 / 1024 / 1024} ГБ").WithName("Размер");
    }
}

public sealed record StartUploadCommand(Guid WorkspaceId, StartUploadRequest File);

/// <summary>
/// Начало загрузки: файл передаётся частями по <see cref="FileLimits.PartSize"/> байт, CRC32 считается по ходу.
/// Прерванную загрузку можно продолжить с <c>nextPart</c>.
/// </summary>
public sealed class StartUploadHandler(IAppDbContext db, WorkspaceAccess access, IFileStorage storage, FileStore files, TimeProvider time)
    : ICommandHandler<StartUploadCommand, UploadStateResponse, Error>
{
    public async Task<Result<UploadStateResponse, Error>> Handle(StartUploadCommand command, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(command.WorkspaceId, WorkspaceAccessLevel.Edit, cancellationToken)).Failed(out var project, out Result<UploadStateResponse, Error> failure))
        {
            return failure;
        }

        var folder = FileNames.NormalizeFolder(command.File.Folder);
        var name = command.File.Name;

        if (await db.ProjectFiles.AnyAsync(file => file.ProjectId == project.Id && file.RelativePath == folder && file.Name == name, cancellationToken))
        {
            return FileErrors.NameTaken(FileNames.Combine(folder, name));
        }

        var fileId = Guid.CreateVersion7();
        var file = new ProjectFile
        {
            Id = fileId,
            ProjectId = project.Id,
            Name = name,
            Extension = FileNames.Extension(name),
            RelativePath = folder,
            Size = command.File.Size,
            StorageKey = FileStore.FileKey(project.Id, fileId),
            CreatedAt = time.GetUtcNow(),
        };
        file.UploadId = await storage.StartUploadAsync(file.StorageKey, cancellationToken);

        db.ProjectFiles.Add(file);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await storage.AbortUploadAsync(file.StorageKey, file.UploadId, CancellationToken.None);

            return FileErrors.NameTaken(FileNames.Combine(folder, name));
        }

        return await files.UploadStateAsync(file, cancellationToken);
    }
}

internal sealed class StartUploadEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapPost("/workspaces/{id:guid}/files", (Guid id, StartUploadRequest request, StartUploadHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new StartUploadCommand(id, request), cancellationToken).ToHttp())
        .Validate<StartUploadRequest>()
        .RequireAuthorization()
        .WithTags("Файлы")
        .WithSummary("Начать загрузку файла")
        .WithDescription("Дальше - части по partSize байт: PUT .../files/{fileId}/parts/{номер}, затем POST .../files/{fileId}/complete.");
}
