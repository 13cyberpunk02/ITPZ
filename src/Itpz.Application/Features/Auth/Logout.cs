using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Audit;
using Itpz.Application.Common.Auth;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Domain.Entities;

namespace Itpz.Application.Features.Auth;

public sealed record LogoutCommand(string? RefreshToken);

public sealed class LogoutHandler(IAppDbContext db, AuditLog audit, TimeProvider time) : ICommandHandler<LogoutCommand, Success, Error>
{
    public async Task<Result<Success, Error>> Handle(LogoutCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(command.RefreshToken))
        {
            return Result.Success;
        }

        var hash = RefreshTokens.Hash(command.RefreshToken);
        var token = await db.RefreshTokens.Include(candidate => candidate.User).FirstOrDefaultAsync(candidate => candidate.TokenHash == hash, cancellationToken);

        if (token is { RevokedAt: null })
        {
            token.RevokedAt = time.GetUtcNow();
            audit.Write(AuditEventType.Logout, "Выход из системы", token.User.Login, actor: token.User);
            await db.SaveChangesAsync(cancellationToken);
        }

        return Result.Success;
    }
}

internal sealed class LogoutEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapDelete("/session", async (LogoutHandler handler, HttpRequest request, HttpResponse response, IOptions<AuthOptions> options, CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(new LogoutCommand(AuthCookies.ReadRefresh(request)), cancellationToken);
            AuthCookies.Clear(response, options.Value);

            return result.ToHttp();
        })
        .AllowAnonymous()
        .WithTags("Сессия")
        .WithSummary("Выход")
        .WithDescription("Отзывает токен обновления и удаляет cookie сессии.");
}
