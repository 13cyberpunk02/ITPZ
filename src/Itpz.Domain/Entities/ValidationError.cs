namespace Itpz.Domain.Entities;

/// <summary>Ошибка последней проверки проекта: место в записке и понятный текст.</summary>
public sealed class ValidationError
{
    public long Id { get; init; }

    public Guid ProjectId { get; init; }

    public Project Project { get; init; } = null!;

    /// <summary>XPath элемента записки.</summary>
    public required string Path { get; init; }

    public required string Message { get; init; }
}
