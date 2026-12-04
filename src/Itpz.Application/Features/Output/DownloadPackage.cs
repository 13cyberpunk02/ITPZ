using System.IO.Compression;
using System.Text;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Audit;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Application.Features.Content;
using Itpz.Application.Features.Files;
using Itpz.Application.Features.Workspaces;
using Itpz.Domain.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Output;

/// <param name="All">true - и файлы, не указанные в записке.</param>
public sealed record DownloadPackageQuery(Guid WorkspaceId, bool All = false);

/// <summary>
/// Итоговый архив для сдачи: XML записки в корне, файлы - по своим папкам, подписи - рядом с файлами.
/// Архив пишется прямо в ответ, без промежуточного файла на сервере.
/// </summary>
public sealed class DownloadPackageHandler(IAppDbContext db, WorkspaceAccess access, IFileStorage storage, AuditLog audit)
    : IQueryHandler<DownloadPackageQuery, GeneratedDownload, Error>
{
    public async Task<Result<GeneratedDownload, Error>> Handle(DownloadPackageQuery query, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(query.WorkspaceId, WorkspaceAccessLevel.Read, cancellationToken, withNote: true)).Failed(out var project, out Result<GeneratedDownload, Error> failure))
        {
            return failure;
        }

        var files = await db.ProjectFiles
            .Where(file => file.ProjectId == project.Id && (file.Status == FileStatus.Linked || (query.All && file.Status == FileStatus.Unlinked)))
            .OrderBy(file => file.RelativePath).ThenBy(file => file.Name)
            .Select(file => new
            {
                Path = FileNames.Combine(file.RelativePath, file.Name),
                file.RelativePath,
                file.StorageKey,
                Signatures = file.Signatures.Select(signature => new { signature.Name, signature.StorageKey }).ToList(),
            })
            .ToListAsync(cancellationToken);

        audit.Write(AuditEventType.Downloaded, query.All ? "Скачан архив со всеми файлами" : "Скачан архив для сдачи", project.Name, $"файлов: {files.Count}");
        await db.SaveChangesAsync(cancellationToken);

        var baseName = SafeName(project.Code ?? project.Name);
        var note = Encoding.UTF8.GetBytes(NoteXml.Serialize(NoteXml.Parse(project.Note.Content)));
        var entries = files
            .SelectMany(file => file.Signatures.Select(signature => (Path: FileNames.Combine(file.RelativePath, signature.Name), Key: signature.StorageKey)).Prepend((file.Path, file.StorageKey)))
            .ToList();

        return new GeneratedDownload($"{baseName}.zip", "application/zip", async (output, token) =>
        {
            await using var zip = await ZipArchive.CreateAsync(output, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: Encoding.UTF8, cancellationToken: token);

            var noteEntry = zip.CreateEntry($"{baseName}.xml", CompressionLevel.Optimal);
            await using (var stream = await noteEntry.OpenAsync(token))
            {
                await stream.WriteAsync(note, token);
            }

            foreach (var (path, key) in entries)
            {
                // Проектные файлы (PDF, модели, сканы) почти не сжимаются - быстрый режим экономит процессор.
                var entry = zip.CreateEntry(path, CompressionLevel.Fastest);
                await using var target = await entry.OpenAsync(token);
                await using var source = await storage.OpenReadAsync(key, token);
                await source.CopyToAsync(target, token);
            }
        });
    }

    private static string SafeName(string name) =>
        string.Concat(name.Select(symbol => Path.GetInvalidFileNameChars().Contains(symbol) || symbol is '/' or '\\' ? '_' : symbol)).Trim();
}

internal sealed class DownloadPackageEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapGet("/workspaces/{id:guid}/package", (Guid id, bool? all, DownloadPackageHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new DownloadPackageQuery(id, all ?? false), cancellationToken).ToFile(cancellationToken))
        .RequireAuthorization()
        .WithTags("Выдача")
        .WithSummary("Итоговый архив проекта")
        .WithDescription("ZIP: XML записки и файлы, указанные в записке, с подписями. all=true - и остальные загруженные файлы.");
}
