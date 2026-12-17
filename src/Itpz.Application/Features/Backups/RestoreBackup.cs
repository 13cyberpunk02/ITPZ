using System.Formats.Tar;
using System.Text;
using System.Text.Json;
using System.Xml;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Audit;
using Itpz.Application.Common.Files;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Application.Common.Schemas;
using Itpz.Application.Features.Checks;
using Itpz.Application.Features.Content;
using Itpz.Application.Features.Files;
using Itpz.Application.Features.Workspaces;
using Itpz.Domain.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Backups;

/// <summary>
/// Восстановление проекта из резервной копии. Копия бывает в десятки гигабайт, поэтому загружается частями
/// во временную папку хранилища (как обычные файлы - через любой прокси с ограничением размера запроса),
/// а затем читается оттуда потоком: файлы раскладываются в хранилище, проект создаётся заново - у того, кто восстанавливает.
/// </summary>
public static class Restores
{
    public static string Prefix(Guid userId, Guid restoreId) => $"restores/{userId:N}/{restoreId:N}/";

    public static string PartKey(Guid userId, Guid restoreId, int number) => $"{Prefix(userId, restoreId)}{number:D6}";

    /// <summary>Брошенные загрузки копий удаляет фоновая очистка.</summary>
    public const string Root = "restores/";

    public const int MaxParts = 10_000;
}

public sealed record RestoreStartResponse(Guid Id, int PartSize);

public sealed record RestoreCompleteRequest(int Parts);

public sealed record RestorePartCommand(Guid RestoreId, int Number, ReadOnlyMemory<byte> Content);

public sealed record RestoreCompleteCommand(Guid RestoreId, int Parts);

public sealed class RestorePartHandler(IFileStorage storage, ICurrentUser currentUser) : ICommandHandler<RestorePartCommand, bool, Error>
{
    public async Task<Result<bool, Error>> Handle(RestorePartCommand command, CancellationToken cancellationToken)
    {
        if (command.Number is < 1 or > Restores.MaxParts)
        {
            return ValidationFailed.For("number", $"Номер части от 1 до {Restores.MaxParts}");
        }

        await storage.PutAsync(Restores.PartKey(currentUser.Id, command.RestoreId, command.Number), command.Content, cancellationToken);

        return true;
    }
}

public sealed class RestoreBackupHandler(
    IAppDbContext db,
    IFileStorage storage,
    ICurrentUser currentUser,
    SchemaCatalog formats,
    CheckRunner checks,
    WorkspaceLoader loader,
    AuditLog audit,
    TimeProvider time) : ICommandHandler<RestoreCompleteCommand, WorkspaceResponse, Error>
{
    public async Task<Result<WorkspaceResponse, Error>> Handle(RestoreCompleteCommand command, CancellationToken cancellationToken)
    {
        if (command.Parts is < 1 or > Restores.MaxParts)
        {
            return ValidationFailed.For("parts", $"Число частей от 1 до {Restores.MaxParts}");
        }

        var parts = Enumerable.Range(1, command.Parts).Select(number => Restores.PartKey(currentUser.Id, command.RestoreId, number)).ToList();
        var stored = new List<string>();

        try
        {
            await using var archive = new PartsStream(storage, parts);
            var result = await RestoreAsync(archive, stored, cancellationToken);

            if (result.Failed(out _, out Result<WorkspaceResponse, Error> _))
            {
                await storage.DeleteAsync(stored, CancellationToken.None);
            }

            return result;
        }
        catch (Exception exception) when (exception is InvalidDataException or FormatException or EndOfStreamException or JsonException or XmlException or RestoreException)
        {
            await storage.DeleteAsync(stored, CancellationToken.None);

            return ValidationFailed.For("archive", exception is RestoreException ? exception.Message : $"Файл не читается как резервная копия ITPZ: {exception.Message}");
        }
        catch
        {
            await storage.DeleteAsync(stored, CancellationToken.None);
            throw;
        }
        finally
        {
            await storage.DeleteAsync(parts, CancellationToken.None);
        }
    }

    private async Task<Result<WorkspaceResponse, Error>> RestoreAsync(Stream archive, List<string> stored, CancellationToken cancellationToken)
    {
        await using var reader = new TarReader(archive);

        if (await reader.GetNextEntryAsync(copyData: false, cancellationToken) is not { Name: ProjectArchive.ManifestEntry, DataStream: { } manifestData })
        {
            return ValidationFailed.For("archive", "Это не резервная копия ITPZ: в начале нет описи manifest.json");
        }

        var manifest = JsonSerializer.Deserialize<ArchiveManifest>(await ReadAllAsync(manifestData, ProjectArchive.MaxManifestSize, cancellationToken), ProjectArchive.Json)
            ?? throw new RestoreException("Опись копии пустая");

        if (manifest.Format != ProjectArchive.FormatName)
        {
            return ValidationFailed.For("archive", "Это не резервная копия проекта ITPZ");
        }

        if (manifest.Version > ProjectArchive.FormatVersion)
        {
            return ValidationFailed.For("archive", "Копия сделана более новой версией программы - сначала обновите программу на этом сервере");
        }

        if (await FindSchemaAsync(manifest.Project.Schema, cancellationToken) is not { } schemaId)
        {
            return ValidationFailed.For("archive", $"Формат записки {manifest.Project.Schema} не загружен на этом сервере. Администратор может добавить его в разделе «Форматы записки».");
        }

        var format = await formats.GetAsync(schemaId, cancellationToken) ?? throw new InvalidOperationException($"Нет версии формата {schemaId}");
        var backupSchemaId = manifest.Backup is { } previous ? await FindSchemaAsync(previous.Schema, cancellationToken) : null;

        var now = time.GetUtcNow();
        var project = new Project
        {
            Name = manifest.Project.Name.Trim(),
            Code = WorkspaceFieldsValidator.Clean(manifest.Project.Code),
            Comment = WorkspaceFieldsValidator.Clean(manifest.Project.Comment),
            Type = manifest.Project.Type,
            Status = manifest.Project.Status,
            IsPublic = manifest.Project.IsPublic,
            OwnerId = currentUser.Id,
            SchemaVersionId = schemaId,
            CreatedAt = manifest.Project.CreatedAt,
            UpdatedAt = now,
        };

        // Что ждём в копии: запись → файл проекта или подпись.
        var expected = new Dictionary<string, Expected>(StringComparer.Ordinal);
        var files = new List<ProjectFile>();

        foreach (var item in manifest.Files)
        {
            var folder = FileNames.NormalizeFolder(item.Folder);

            if (!FileNames.IsValidName(item.Name) || !FileNames.IsValidFolder(folder) || item.Size is < 0 or > FileLimits.MaxFileSize || item.Status == FileStatus.Uploading)
            {
                throw new RestoreException($"В описи копии недопустимый файл «{FileNames.Combine(item.Folder, item.Name)}»");
            }

            var fileId = Guid.CreateVersion7();
            var file = new ProjectFile
            {
                Id = fileId,
                ProjectId = project.Id,
                Name = item.Name,
                Extension = FileNames.Extension(item.Name),
                RelativePath = folder,
                Size = item.Size,
                Checksum = item.Checksum,
                Status = item.Status,
                StorageKey = FileStore.FileKey(project.Id, fileId),
                CreatedAt = item.CreatedAt,
            };
            files.Add(file);

            if (!expected.TryAdd(item.Entry, new Expected(file, null, item.Size, item.Checksum)))
            {
                throw new RestoreException($"В описи копии дважды указан «{item.Entry}»");
            }

            foreach (var sign in item.Signatures)
            {
                if (!FileNames.IsValidName(sign.Name) || sign.Size is < 1 or > FileLimits.MaxSignatureSize)
                {
                    throw new RestoreException($"В описи копии недопустимая подпись «{sign.Name}»");
                }

                var signatureId = Guid.CreateVersion7();
                var signature = new FileSignature
                {
                    Id = signatureId,
                    FileId = file.Id,
                    Name = sign.Name,
                    Size = sign.Size,
                    Checksum = sign.Checksum,
                    StorageKey = FileStore.SignatureKey(project.Id, file.Id, signatureId),
                };
                file.Signatures.Add(signature);

                if (!expected.TryAdd(sign.Entry, new Expected(file, signature, sign.Size, sign.Checksum)))
                {
                    throw new RestoreException($"В описи копии дважды указан «{sign.Entry}»");
                }
            }
        }

        if (files.GroupBy(file => (file.RelativePath.ToUpperInvariant(), file.Name.ToUpperInvariant())).Any(group => group.Count() > 1))
        {
            throw new RestoreException("В описи копии два файла с одинаковым именем в одной папке");
        }

        string? note = null;
        string? backupNote = null;
        var received = new HashSet<string>(StringComparer.Ordinal);

        while (await reader.GetNextEntryAsync(copyData: false, cancellationToken) is { } entry)
        {
            if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile) || entry.DataStream is not { } data)
            {
                continue;
            }

            if (entry.Name == manifest.Note)
            {
                note = Encoding.UTF8.GetString(await ReadAllAsync(data, ProjectArchive.MaxNoteSize, cancellationToken));
            }
            else if (manifest.Backup is { } saved && entry.Name == saved.Entry)
            {
                backupNote = Encoding.UTF8.GetString(await ReadAllAsync(data, ProjectArchive.MaxNoteSize, cancellationToken));
            }
            else if (expected.TryGetValue(entry.Name, out var target) && received.Add(entry.Name))
            {
                var key = target.Signature?.StorageKey ?? target.File.StorageKey;
                stored.Add(key);
                var (size, crc) = await StoreAsync(key, data, target.Size, cancellationToken);
                var path = FileNames.Combine(target.File.RelativePath, target.Signature?.Name ?? target.File.Name);

                if (size != target.Size || !string.Equals(Crc32.Format(crc), target.Checksum, StringComparison.OrdinalIgnoreCase))
                {
                    throw new RestoreException($"Файл «{path}» в копии повреждён: не совпадает размер или контрольная сумма");
                }
            }
        }

        if (expected.Keys.FirstOrDefault(name => !received.Contains(name)) is { } missing)
        {
            throw new RestoreException($"Копия неполная: нет «{missing}»");
        }

        if (note is null)
        {
            throw new RestoreException("В копии нет записки");
        }

        var document = NoteXml.Parse(note);

        if (document.Root is not { } root || root.Name.LocalName != format.Root.Name || root.Name.NamespaceName.Length > 0)
        {
            throw new RestoreException("Записка в копии не соответствует своему формату");
        }

        project.Note = new NoteDocument { ProjectId = project.Id, Content = NoteXml.Serialize(document), UpdatedAt = now };

        if (manifest.Backup is { } before && backupNote is not null && backupSchemaId is { } beforeSchemaId)
        {
            project.Backup = new NoteBackup
            {
                ProjectId = project.Id,
                SchemaVersionId = beforeSchemaId,
                Content = backupNote,
                Lost = before.Lost,
                Moved = before.Moved,
                CreatedAt = before.CreatedAt,
                CreatedById = currentUser.Id,
            };
        }

        db.Projects.Add(project);
        db.ProjectFiles.AddRange(files);
        await checks.RefreshAsync(project, document, format, cancellationToken);
        audit.Write(AuditEventType.ProjectCreated, "Проект восстановлен из резервной копии", project.Name, $"файлов: {files.Count}");
        await db.SaveChangesAsync(cancellationToken);

        return await loader.LoadAsync(project.Id, cancellationToken);
    }

    private async Task<int?> FindSchemaAsync(string name, CancellationToken cancellationToken)
    {
        if (SchemaCompiler.TryParseVersion(name) is not var (major, minor))
        {
            return null;
        }

        return await db.SchemaVersions.Where(version => version.Major == major && version.Minor == minor).Select(version => (int?)version.Id).FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>Файл из копии - в хранилище: небольшой одним запросом, большой - частями; попутно считается CRC32.</summary>
    private async Task<(long Size, uint Crc)> StoreAsync(string key, Stream data, long expectedSize, CancellationToken cancellationToken)
    {
        var buffer = new byte[FileLimits.PartSize];
        var crc = 0u;
        long total = 0;

        var first = await data.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);
        crc = Crc32.Append(crc, buffer.AsSpan(0, first));
        total += first;

        if (first < buffer.Length)
        {
            await storage.PutAsync(key, buffer.AsMemory(0, first), cancellationToken);

            return (total, crc);
        }

        var uploadId = await storage.StartUploadAsync(key, cancellationToken);
        var etags = new List<(int, string)>();

        try
        {
            var length = first;
            var number = 1;

            while (length > 0)
            {
                etags.Add((number, await storage.UploadPartAsync(key, uploadId, number, buffer.AsMemory(0, length), cancellationToken)));
                number++;

                if (total > expectedSize)
                {
                    break;
                }

                length = await data.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);
                crc = Crc32.Append(crc, buffer.AsSpan(0, length));
                total += length;
            }

            await storage.CompleteUploadAsync(key, uploadId, etags, cancellationToken);
        }
        catch
        {
            await storage.AbortUploadAsync(key, uploadId, CancellationToken.None);
            throw;
        }

        return (total, crc);
    }

    private static async Task<byte[]> ReadAllAsync(Stream data, int limit, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];

        while (await data.ReadAsync(chunk, cancellationToken) is var read and > 0)
        {
            if (buffer.Length + read > limit)
            {
                throw new RestoreException("Запись копии больше допустимого размера");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private sealed record Expected(ProjectFile File, FileSignature? Signature, long Size, string Checksum);
}

/// <summary>Ошибка содержимого копии - показывается человеку как есть.</summary>
internal sealed class RestoreException(string message) : Exception(message);

/// <summary>Части загруженной копии в хранилище, читаемые одна за другой как один поток.</summary>
internal sealed class PartsStream(IFileStorage storage, IReadOnlyList<string> keys) : Stream
{
    private int index = -1;
    private Stream? current;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        // Пустой запрос - не конец части: TarReader так проверяет выравнивание.
        if (buffer.IsEmpty)
        {
            return 0;
        }

        while (true)
        {
            if (current is null)
            {
                if (++index >= keys.Count)
                {
                    return 0;
                }

                try
                {
                    current = await storage.OpenReadAsync(keys[index], cancellationToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    throw new RestoreException($"Копия загружена не полностью: нет части {index + 1} из {keys.Count}. Загрузите файл ещё раз.");
                }
            }

            var read = await current.ReadAsync(buffer, cancellationToken);

            if (read > 0)
            {
                return read;
            }

            await current.DisposeAsync();
            current = null;
        }
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override async ValueTask DisposeAsync()
    {
        if (current is not null)
        {
            await current.DisposeAsync();
        }

        await base.DisposeAsync();
    }
}

internal sealed class RestoreEndpoints : IEndpoint
{
    public void Map(IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/restores").RequireAuthorization().WithTags("Резервные копии");

        group.MapPost("", () => Results.Ok(new RestoreStartResponse(Guid.CreateVersion7(), FileLimits.PartSize)))
            .WithSummary("Начать восстановление из копии")
            .WithDescription("Возвращает идентификатор и размер части: файл копии загружается частями, затем - complete.");

        group.MapPut("/{id:guid}/parts/{number:int}", async (Guid id, int number, HttpRequest request, RestorePartHandler handler, CancellationToken cancellationToken) =>
            {
                if (request.ContentLength is > FileLimits.PartSize)
                {
                    return ((Result<bool, Error>)ValidationFailed.For("content", $"Часть не больше {FileLimits.PartSize} байт")).ToHttp();
                }

                using var buffer = new MemoryStream();
                await request.Body.CopyToAsync(buffer, cancellationToken);

                if (buffer.Length > FileLimits.PartSize)
                {
                    return ((Result<bool, Error>)ValidationFailed.For("content", $"Часть не больше {FileLimits.PartSize} байт")).ToHttp();
                }

                return (await handler.Handle(new RestorePartCommand(id, number, buffer.GetBuffer().AsMemory(0, (int)buffer.Length)), cancellationToken)).ToHttp();
            })
            .Accepts<byte[]>("application/octet-stream")
            .WithSummary("Часть файла копии")
            .WithDescription("Тело - байты части (application/octet-stream), номера с 1.");

        group.MapPost("/{id:guid}/complete", async (Guid id, RestoreCompleteRequest request, RestoreBackupHandler handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new RestoreCompleteCommand(id, request.Parts), cancellationToken)).ToHttp())
            .WithSummary("Восстановить проект из загруженной копии")
            .WithDescription("Создаёт новый проект с запиской и всеми файлами копии; владелец - текущий пользователь. Загруженные части удаляются.");

        group.MapDelete("/{id:guid}", async (Guid id, IFileStorage storage, ICurrentUser currentUser, CancellationToken cancellationToken) =>
            {
                var keys = await storage.ListAsync(Restores.Prefix(currentUser.Id, id), cancellationToken);
                await storage.DeleteAsync([.. keys.Select(item => item.Key)], cancellationToken);

                return Results.NoContent();
            })
            .WithSummary("Отменить восстановление")
            .WithDescription("Удаляет загруженные части копии.");
    }
}
