namespace Itpz.Domain.Entities;

/// <summary>
/// XML пояснительной записки. Отдельная таблица 1:1 с проектом - списки проектов не тянут документ.
/// </summary>
public sealed class NoteDocument
{
    public Guid ProjectId { get; init; }

    public Project Project { get; init; } = null!;

    /// <summary>Документ по XSD версии схемы проекта (столбец типа xml).</summary>
    public required string Content { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Версия строки (xmin в PostgreSQL): защита от одновременной правки.</summary>
    public uint Version { get; set; }
}
