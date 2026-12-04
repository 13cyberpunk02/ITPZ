namespace Itpz.Domain.Entities;

/// <summary>Ошибка последней проверки проекта: место в записке и понятный текст.</summary>
public sealed class ValidationError
{
    public long Id { get; init; }

    public Guid ProjectId { get; init; }

    public Project Project { get; init; } = null!;

    /// <summary>XPath места ошибки (поля, раздела или атрибута).</summary>
    public required string Path { get; init; }

    /// <summary>XPath раздела, который нужно открыть, чтобы исправить ошибку.</summary>
    public required string Section { get; init; }

    /// <summary>Название раздела для списка ошибок, например «Документ №2 «Градостроительный план»».</summary>
    public required string SectionLabel { get; init; }

    public required string Message { get; init; }
}
