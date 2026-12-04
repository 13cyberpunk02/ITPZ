namespace Itpz.Domain.Entities;

/// <summary>Файл проекта в хранилище S3 (SeaweedFS).</summary>
public sealed class ProjectFile
{
    public Guid Id { get; init; } = Guid.CreateVersion7();

    public Guid ProjectId { get; init; }

    public Project Project { get; init; } = null!;

    public required string Name { get; set; }

    /// <summary>Расширение без точки, в нижнем регистре.</summary>
    public required string Extension { get; set; }

    /// <summary>Папка внутри итогового архива ("" - корень).</summary>
    public string RelativePath { get; set; } = string.Empty;

    public long Size { get; set; }

    /// <summary>CRC32 содержимого (8 шестнадцатеричных символов), как требует схема.</summary>
    public string? Checksum { get; set; }

    public FileStatus Status { get; set; } = FileStatus.Uploading;

    /// <summary>Ключ объекта в бакете.</summary>
    public required string StorageKey { get; init; }

    /// <summary>Идентификатор многочастной загрузки S3, пока файл загружается.</summary>
    public string? UploadId { get; set; }

    public DateTimeOffset CreatedAt { get; init; }

    public ICollection<FilePart> Parts { get; } = [];

    public ICollection<FileSignature> Signatures { get; } = [];
}
