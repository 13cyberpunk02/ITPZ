namespace Itpz.Domain.Entities;

/// <summary>Открепленная электронная подпись файла (.sig).</summary>
public sealed class FileSignature
{
    public Guid Id { get; init; } = Guid.CreateVersion7();

    public Guid FileId { get; init; }

    public ProjectFile File { get; init; } = null!;

    public required string Name { get; set; }

    public long Size { get; init; }

    public required string Checksum { get; init; }

    public required string StorageKey { get; init; }
}
