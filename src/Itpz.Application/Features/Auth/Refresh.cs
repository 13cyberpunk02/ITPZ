using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Auth;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;

namespace Itpz.Application.Features.Auth;

public sealed record RefreshCommand(string? RefreshToken);

/// <summary>
/// Обновление сессии с заменой токена обновления.
/// Повторное использование уже заменённого токена - признак кражи: отзываются все сессии пользователя.
/// Исключение - короткое окно после замены: две вкладки могли обновиться одновременно.
/// </summary>
public sealed class RefreshHandler(
    IAppDbContext db,
    AuthSessionIssuer sessions,
    TimeProvider time,
    ILogger<RefreshHandler> logger) : ICommandHandler<RefreshCommand, AuthSession, Unauthorized>
{
    internal static readonly TimeSpan ConcurrentRefreshWindow = TimeSpan.FromSeconds(30);

    private static readonly Unauthorized Expired = new("Сессия истекла. Войдите снова.");

    public async Task<Result<AuthSession, Unauthorized>> Handle(RefreshCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(command.RefreshToken))
        {
            return Expired;
        }

        var hash = RefreshTokens.Hash(command.RefreshToken);
        var token = await db.RefreshTokens.Include(candidate => candidate.User).FirstOrDefaultAsync(candidate => candidate.TokenHash == hash, cancellationToken);
        var now = time.GetUtcNow();

        if (token is null || token.ExpiresAt <= now || !token.User.IsActive)
        {
            return Expired;
        }

        if (token.RevokedAt is { } revokedAt)
        {
            var concurrent = token.ReplacedById is not null && now - revokedAt <= ConcurrentRefreshWindow;

            if (!concurrent)
            {
                logger.LogWarning("Повторное использование токена обновления пользователя {Login}: все сессии отозваны", token.User.Login);
                await db.RefreshTokens
                    .Where(candidate => candidate.UserId == token.UserId && candidate.RevokedAt == null)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(candidate => candidate.RevokedAt, now), cancellationToken);

                return Expired;
            }
        }

        var session = sessions.Issue(token.User);

        if (token.RevokedAt is null)
        {
            token.RevokedAt = now;
            token.ReplacedById = session.RefreshTokenId;
        }

        await db.SaveChangesAsync(cancellationToken);

        return session;
    }
}

internal sealed class RefreshEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapPost("/session/renew", async (RefreshHandler handler, HttpRequest request, HttpResponse response, IOptions<AuthOptions> options, CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(new RefreshCommand(AuthCookies.ReadRefresh(request)), cancellationToken);

            if (result is AuthSession session)
            {
                AuthCookies.Write(response, session, options.Value);
            }
            else
            {
                AuthCookies.Clear(response, options.Value);
            }

            return result.Map(session => session.User).ToHttp();
        })
        .AllowAnonymous()
        .WithTags("Сессия")
        .WithSummary("Обновление сессии")
        .WithDescription("Берёт токен обновления из cookie, выдаёт новые cookie. 401 - нужно войти заново.");
}
