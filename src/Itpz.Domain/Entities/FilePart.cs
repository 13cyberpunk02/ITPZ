namespace Itpz.Domain.Entities;

/// <summary>Часть многочастной загрузки: нужна, чтобы досчитать CRC32 и завершить загрузку в S3.</summary>
public sealed class FilePart
{
    public long Id { get; init; }

    public Guid FileId { get; init; }

    public ProjectFile File { get; init; } = null!;

    public int PartNumber { get; init; }

    public required string ETag { get; init; }

    public long Size { get; init; }

    /// <summary>CRC32 файла с начала по эту часть включительно.</summary>
    public uint IncrementalCrc { get; init; }
}
