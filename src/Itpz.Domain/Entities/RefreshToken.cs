namespace Itpz.Domain.Entities;

/// <summary>
/// Токен обновления сессии. Хранится только SHA-256 хэш: утечка базы не даёт войти.
/// При каждом обновлении заменяется новым (<see cref="ReplacedById"/>).
/// </summary>
public sealed class RefreshToken
{
    public Guid Id { get; init; } = Guid.CreateVersion7();

    public Guid UserId { get; init; }

    public User User { get; init; } = null!;

    public required string TokenHash { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset ExpiresAt { get; init; }

    public DateTimeOffset? RevokedAt { get; set; }

    /// <summary>Токен, выданный взамен этого при обновлении сессии.</summary>
    public Guid? ReplacedById { get; set; }

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && ExpiresAt > now;
}
