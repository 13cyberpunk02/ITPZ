namespace Itpz.Domain.Entities;

/// <summary>Запись журнала событий (вход, изменения проектов, файлов, пользователей).</summary>
public sealed class AuditEvent
{
    public long Id { get; init; }

    public DateTimeOffset OccurredAt { get; init; }

    public AuditEventType Type { get; init; }

    /// <summary>Кто выполнил действие; null - пользователь удалён или действие системное.</summary>
    public Guid? UserId { get; init; }

    public User? User { get; init; }

    /// <summary>ФИО на момент события - журнал читается и после удаления пользователя.</summary>
    public required string UserName { get; init; }

    public required string Title { get; init; }

    /// <summary>Объект события: название проекта, файла, логин пользователя.</summary>
    public string? Entity { get; init; }

    public string? Details { get; init; }

    /// <summary>Дополнительные поля события (столбец jsonb).</summary>
    public Dictionary<string, string> Properties { get; init; } = [];
}
