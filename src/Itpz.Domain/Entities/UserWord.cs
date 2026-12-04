namespace Itpz.Domain.Entities;

/// <summary>Слово из личного словаря пользователя для проверки орфографии.</summary>
public sealed class UserWord
{
    public long Id { get; init; }

    public Guid UserId { get; init; }

    public User User { get; init; } = null!;

    public required string Word { get; init; }

    public DateTimeOffset AddedAt { get; init; }
}
