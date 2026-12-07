namespace Itpz.Domain.Entities;

/// <summary>Проект: одна пояснительная записка и её файлы.</summary>
public sealed class Project
{
    public Guid Id { get; init; } = Guid.CreateVersion7();

    public required string Name { get; set; }

    /// <summary>Шифр проекта.</summary>
    public string? Code { get; set; }

    public string? Comment { get; set; }

    public ProjectType Type { get; set; }

    public ProjectStatus Status { get; set; } = ProjectStatus.Draft;

    /// <summary>Открытый проект видят все пользователи.</summary>
    public bool IsPublic { get; set; }

    public Guid OwnerId { get; set; }

    public User Owner { get; set; } = null!;

    public int SchemaVersionId { get; set; }

    public SchemaVersion SchemaVersion { get; set; } = null!;

    public NoteDocument Note { get; set; } = null!;

    /// <summary>Записка до последнего перевода на другую версию формата; null - не переводился или отметка снята.</summary>
    public NoteBackup? Backup { get; set; }

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Дата последней полной проверки; null - проверка не запускалась.</summary>
    public DateTimeOffset? ValidatedAt { get; set; }

    /// <summary>В корзине с этой даты; окончательно удаляется фоновой очисткой.</summary>
    public DateTimeOffset? DeletedAt { get; set; }

    public ICollection<ValidationError> ValidationErrors { get; } = [];

    public ICollection<ProjectFile> Files { get; } = [];
}
