namespace Itpz.Domain.Entities;

/// <summary>
/// Записка до перевода проекта на другую версию формата: чтобы вернуть всё как было
/// и чтобы не потерять значения, которым в новой версии нет места. Одна на проект - от последнего перевода.
/// </summary>
public sealed class NoteBackup
{
    public Guid ProjectId { get; init; }

    public Project Project { get; init; } = null!;

    /// <summary>Версия формата, на которой проект был до перевода.</summary>
    public int SchemaVersionId { get; init; }

    public SchemaVersion SchemaVersion { get; init; } = null!;

    /// <summary>XML записки до перевода.</summary>
    public required string Content { get; init; }

    /// <summary>Не перенесённые значения (JSON-массив: место, подпись, значение).</summary>
    public required string Lost { get; init; }

    /// <summary>Перенесено заполненных значений.</summary>
    public int Moved { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public Guid CreatedById { get; init; }
}
