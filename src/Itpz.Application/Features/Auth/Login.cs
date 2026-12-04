using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Audit;
using Itpz.Application.Common.Auth;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Application.Common.Validation;
using Itpz.Domain.Entities;

namespace Itpz.Application.Features.Auth;

public sealed record LoginRequest(string Login, string Password);

internal sealed class LoginValidator : AbstractValidator<LoginRequest>
{
    public LoginValidator()
    {
        RuleFor(request => request.Login).NotEmpty().WithName("Логин");
        RuleFor(request => request.Password).NotEmpty().WithName("Пароль");
    }
}

public sealed class LoginHandler(
    IAppDbContext db,
    IPasswordHasher passwords,
    AuthSessionIssuer sessions,
    AuditLog audit,
    ILogger<LoginHandler> logger) : ICommandHandler<LoginRequest, AuthSession, Unauthorized>
{
    public async Task<Result<AuthSession, Unauthorized>> Handle(LoginRequest command, CancellationToken cancellationToken)
    {
        var login = User.NormalizeLogin(command.Login);
        var user = await db.Users.FirstOrDefaultAsync(candidate => candidate.Login == login, cancellationToken);

        // Пароль проверяется и для несуществующего логина - по времени ответа нельзя узнать, есть ли такой пользователь.
        if (!passwords.Verify(command.Password, user?.PasswordHash ?? string.Empty) || user is null)
        {
            logger.LogWarning("Неудачная попытка входа: {Login}", login);
            audit.Write(AuditEventType.LoginFailed, "Неверный логин или пароль", login, actor: user, actorName: "Неизвестный пользователь");
            await db.SaveChangesAsync(cancellationToken);

            return new Unauthorized("Неверный логин или пароль");
        }

        if (!user.IsActive)
        {
            logger.LogWarning("Попытка входа заблокированного пользователя: {Login}", login);
            audit.Write(AuditEventType.LoginFailed, "Попытка входа отключённого пользователя", login, actor: user);
            await db.SaveChangesAsync(cancellationToken);

            return new Unauthorized("Учётная запись заблокирована. Обратитесь к администратору.");
        }

        var session = sessions.Issue(user);
        audit.Write(AuditEventType.Login, "Вход в систему", user.Login, actor: user);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Вход: {Login}", login);

        return session;
    }
}

internal sealed class LoginEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapPost("/session", async (LoginRequest request, LoginHandler handler, HttpResponse response, IOptions<AuthOptions> options, CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(request, cancellationToken);

            if (result is AuthSession session)
            {
                AuthCookies.Write(response, session, options.Value);
            }

            return result.Map(session => session.User).ToHttp();
        })
        .Validate<LoginRequest>()
        .AllowAnonymous()
        .RequireRateLimiting(Policies.LoginRateLimit)
        .WithTags("Сессия")
        .WithSummary("Вход по логину и паролю")
        .WithDescription("Устанавливает HttpOnly-cookie сессии и возвращает данные пользователя.");
}
