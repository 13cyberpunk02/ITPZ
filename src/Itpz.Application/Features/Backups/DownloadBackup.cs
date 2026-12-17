using System.Formats.Tar;
using System.Text;
using System.Text.Json;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Audit;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Application.Features.Workspaces;
using Itpz.Domain.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Backups;

public sealed record DownloadBackupQuery(Guid WorkspaceId);

/// <summary>
/// Резервная копия проекта со всеми файлами - чтобы перенести проект на другой сервер
/// или восстановить его. Пишется прямо в ответ, без промежуточного файла.
/// </summary>
public sealed class DownloadBackupHandler(IAppDbContext db, WorkspaceAccess access, IFileStorage storage, AuditLog audit, TimeProvider time)
    : IQueryHandler<DownloadBackupQuery, GeneratedDownload, Error>
{
    public async Task<Result<GeneratedDownload, Error>> Handle(DownloadBackupQuery query, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(query.WorkspaceId, WorkspaceAccessLevel.Read, cancellationToken, withNote: true)).Failed(out var project, out Result<GeneratedDownload, Error> failure))
        {
            return failure;
        }

        var schema = await db.SchemaVersions.Where(version => version.Id == project.SchemaVersionId).Select(version => new { version.Major, version.Minor }).FirstAsync(cancellationToken);

        var backup = await db.NoteBackups
            .Where(candidate => candidate.ProjectId == project.Id)
            .Select(candidate => new { candidate.Content, candidate.Lost, candidate.Moved, candidate.CreatedAt, candidate.SchemaVersion.Major, candidate.SchemaVersion.Minor })
            .FirstOrDefaultAsync(cancellationToken);

        // Незавершённые загрузки не попадают в копию: их данных ещё нет целиком.
        var files = await db.ProjectFiles
            .Where(file => file.ProjectId == project.Id && file.Status != FileStatus.Uploading && file.Checksum != null)
            .OrderBy(file => file.RelativePath).ThenBy(file => file.Name)
            .Select(file => new
            {
                file.Name,
                file.RelativePath,
                file.Size,
                file.Checksum,
                file.Status,
                file.CreatedAt,
                file.StorageKey,
                Signatures = file.Signatures.OrderBy(signature => signature.Name).Select(signature => new { signature.Name, signature.Size, signature.Checksum, signature.StorageKey }).ToList(),
            })
            .ToListAsync(cancellationToken);

        var manifest = new ArchiveManifest(
            ProjectArchive.FormatName,
            ProjectArchive.FormatVersion,
            time.GetUtcNow(),
            new ArchiveProject(project.Name, project.Code, project.Comment, project.Type, project.Status, project.IsPublic, $"{schema.Major:D2}.{schema.Minor:D2}", project.CreatedAt),
            ProjectArchive.NoteEntry,
            backup is null ? null : new ArchiveNoteBackup($"{backup.Major:D2}.{backup.Minor:D2}", ProjectArchive.BackupEntry, backup.Lost, backup.Moved, backup.CreatedAt),
            [.. files.Select(file => new ArchiveFile(
                ProjectArchive.FileEntry(file.RelativePath, file.Name),
                file.Name,
                file.RelativePath,
                file.Size,
                file.Checksum!,
                file.Status,
                file.CreatedAt,
                [.. file.Signatures.Select(signature => new ArchiveSignature(ProjectArchive.SignatureEntry(file.RelativePath, file.Name, signature.Name), signature.Name, signature.Size, signature.Checksum))]))]);

        var entries = files.SelectMany(file => file.Signatures
                .Select(signature => (Entry: ProjectArchive.SignatureEntry(file.RelativePath, file.Name, signature.Name), Key: signature.StorageKey, signature.Size))
                .Prepend((Entry: ProjectArchive.FileEntry(file.RelativePath, file.Name), Key: file.StorageKey, file.Size)))
            .ToList();

        audit.Write(AuditEventType.Downloaded, "Скачана резервная копия проекта", project.Name, $"файлов: {files.Count}");
        await db.SaveChangesAsync(cancellationToken);

        var note = project.Note.Content;
        var name = SafeName(project.Code ?? project.Name);

        return new GeneratedDownload($"{name}{ProjectArchive.Extension}", ProjectArchive.ContentType, async (output, token) =>
        {
            await using var writer = new TarWriter(output, TarEntryFormat.Pax, leaveOpen: true);

            await WriteAsync(writer, ProjectArchive.ManifestEntry, JsonSerializer.SerializeToUtf8Bytes(manifest, ProjectArchive.Json), token);
            await WriteAsync(writer, ProjectArchive.NoteEntry, Encoding.UTF8.GetBytes(note), token);

            if (backup is not null)
            {
                await WriteAsync(writer, ProjectArchive.BackupEntry, Encoding.UTF8.GetBytes(backup.Content), token);
            }

            foreach (var (entry, key, size) in entries)
            {
                await using var data = new KnownLengthStream(await storage.OpenReadAsync(key, token), size);
                await writer.WriteEntryAsync(new PaxTarEntry(TarEntryType.RegularFile, entry) { DataStream = data }, token);
            }
        });
    }

    private static async Task WriteAsync(TarWriter writer, string name, byte[] content, CancellationToken cancellationToken)
    {
        using var data = new MemoryStream(content, writable: false);
        await writer.WriteEntryAsync(new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = data }, cancellationToken);
    }

    private static string SafeName(string name) =>
        string.Concat(name.Select(symbol => Path.GetInvalidFileNameChars().Contains(symbol) || symbol is '/' or '\\' ? '_' : symbol)).Trim();
}

internal sealed class DownloadBackupEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapGet("/workspaces/{id:guid}/backup", (Guid id, DownloadBackupHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new DownloadBackupQuery(id), cancellationToken).ToFile(cancellationToken))
        .RequireAuthorization()
        .WithTags("Резервные копии")
        .WithSummary("Резервная копия проекта")
        .WithDescription("Файл .itpz (TAR): опись manifest.json, записка и все файлы проекта с подписями. Восстанавливается на любом сервере ITPZ.");
}
