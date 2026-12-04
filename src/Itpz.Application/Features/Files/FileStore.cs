using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Files;
using Itpz.Application.Common.Results;
using Itpz.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Files;

/// <summary>Общие операции над файлами проекта для срезов.</summary>
public sealed class FileStore(IAppDbContext db)
{
    public static string FileKey(Guid projectId, Guid fileId) => $"workspaces/{projectId:N}/files/{fileId:N}";

    public static string SignatureKey(Guid projectId, Guid fileId, Guid signatureId) => $"workspaces/{projectId:N}/files/{fileId:N}/signatures/{signatureId:N}";

    public static int TotalParts(long size) => (int)Math.Max(1, (size + FileLimits.PartSize - 1) / FileLimits.PartSize);

    public static int ExpectedPartSize(long size, int partNumber) => (int)Math.Min(FileLimits.PartSize, size - ((long)(partNumber - 1) * FileLimits.PartSize));

    public async Task<Result<ProjectFile, Error>> FindAsync(Guid projectId, Guid fileId, CancellationToken cancellationToken, bool withParts = false, bool withSignatures = false)
    {
        var files = db.ProjectFiles.Where(file => file.ProjectId == projectId && file.Id == fileId);

        if (withParts)
        {
            files = files.Include(file => file.Parts);
        }

        if (withSignatures)
        {
            files = files.Include(file => file.Signatures);
        }

        return await files.FirstOrDefaultAsync(cancellationToken) is { } found ? found : FileErrors.NotFound;
    }

    public async Task<FileResponse> ResponseAsync(Guid fileId, CancellationToken cancellationToken) =>
        await db.ProjectFiles.Where(file => file.Id == fileId).Select(FileResponse.Projection).FirstAsync(cancellationToken);

    public async Task<UploadStateResponse> UploadStateAsync(ProjectFile file, CancellationToken cancellationToken)
    {
        var uploaded = await db.FileParts.CountAsync(part => part.FileId == file.Id, cancellationToken);

        return new UploadStateResponse(await ResponseAsync(file.Id, cancellationToken), FileLimits.PartSize, uploaded + 1, TotalParts(file.Size));
    }
}
