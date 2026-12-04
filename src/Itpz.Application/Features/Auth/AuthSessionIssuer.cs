using Microsoft.Extensions.Options;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Auth;
using Itpz.Application.Features.Users;
using Itpz.Domain.Entities;

namespace Itpz.Application.Features.Auth;

/// <summary>Выдаёт новую сессию: JWT + токен обновления. Сохранение - за вызывающим обработчиком.</summary>
public sealed class AuthSessionIssuer(IAppDbContext db, IAccessTokenIssuer accessTokens, IOptions<AuthOptions> options, TimeProvider time)
{
    public AuthSession Issue(User user)
    {
        var now = time.GetUtcNow();
        var (accessToken, accessExpiresAt) = accessTokens.Issue(user);
        var refreshToken = RefreshTokens.Generate();
        var stored = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = RefreshTokens.Hash(refreshToken),
            CreatedAt = now,
            ExpiresAt = now + options.Value.RefreshTokenLifetime,
        };

        db.RefreshTokens.Add(stored);

        return new AuthSession(UserResponse.From(user), accessToken, accessExpiresAt, stored.Id, refreshToken, stored.ExpiresAt);
    }
}
