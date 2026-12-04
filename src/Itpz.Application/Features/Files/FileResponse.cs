using System.Linq.Expressions;
using Itpz.Domain.Entities;

namespace Itpz.Application.Features.Files;

public sealed record SignatureResponse(Guid Id, string Name, long Size, string Checksum);

/// <param name="Folder">Папка внутри итогового архива ("" - корень).</param>
/// <param name="Checksum">CRC32 (8 шестнадцатеричных символов); null, пока файл загружается.</param>
/// <param name="Received">Сколько байт уже загружено (для продолжения прерванной загрузки).</param>
public sealed record FileResponse(
    Guid Id,
    string Name,
    string Folder,
    string Extension,
    long Size,
    string? Checksum,
    FileStatus Status,
    DateTimeOffset CreatedAt,
    long Received,
    IReadOnlyList<SignatureResponse> Signatures)
{
    public static readonly Expression<Func<ProjectFile, FileResponse>> Projection = file => new FileResponse(
        file.Id,
        file.Name,
        file.RelativePath,
        file.Extension,
        file.Size,
        file.Checksum,
        file.Status,
        file.CreatedAt,
        file.Status == FileStatus.Uploading ? file.Parts.Sum(part => part.Size) : file.Size,
        file.Signatures.OrderBy(signature => signature.Name).Select(signature => new SignatureResponse(signature.Id, signature.Name, signature.Size, signature.Checksum)).ToList());
}

/// <param name="PartSize">Размер части: все части, кроме последней, ровно такого размера.</param>
/// <param name="NextPart">Номер следующей части (продолжение загрузки после обрыва).</param>
public sealed record UploadStateResponse(FileResponse File, int PartSize, int NextPart, int TotalParts);
