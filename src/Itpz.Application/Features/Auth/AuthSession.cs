using Itpz.Application.Features.Users;

namespace Itpz.Application.Features.Auth;

/// <summary>Выданная сессия. Токены уходят только в HttpOnly-cookie, в тело ответа - данные пользователя.</summary>
public sealed record AuthSession(
    UserResponse User,
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    Guid RefreshTokenId,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt);
