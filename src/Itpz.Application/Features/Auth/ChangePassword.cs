using FluentValidation;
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
using Itpz.Application.Common.Validation;
using Itpz.Domain.Entities;

namespace Itpz.Application.Features.Auth;

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

internal sealed class ChangePasswordValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordValidator()
    {
        RuleFor(request => request.CurrentPassword).NotEmpty().WithName("Текущий пароль");
        RuleFor(request => request.NewPassword).Password().WithName("Новый пароль")
            .NotEqual(request => request.CurrentPassword).WithMessage("Новый пароль должен отличаться от текущего");
    }
}

/// <summary>Смена своего пароля: все прочие сессии (другие устройства) завершаются, текущая продолжается с новыми токенами.</summary>
public sealed class ChangePasswordHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    IPasswordHasher passwords,
    AuthSessionIssuer sessions,
    AuditLog audit,
    TimeProvider time) : ICommandHandler<ChangePasswordRequest, AuthSession, Unauthorized>
{
    public async Task<Result<AuthSession, Unauthorized>> Handle(ChangePasswordRequest command, CancellationToken cancellationToken)
    {
        var user = await db.Users.FirstOrDefaultAsync(candidate => candidate.Id == currentUser.Id && candidate.IsActive, cancellationToken);

        if (user is null)
        {
            return new Unauthorized("Учётная запись недоступна. Войдите снова.");
        }

        if (!passwords.Verify(command.CurrentPassword, user.PasswordHash))
        {
            return ValidationFailed.For("currentPassword", "Текущий пароль указан неверно");
        }

        user.PasswordHash = passwords.Hash(command.NewPassword);
        await db.RefreshTokens
            .Where(token => token.UserId == user.Id && token.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedAt, time.GetUtcNow()), cancellationToken);

        var session = sessions.Issue(user);
        audit.Write(AuditEventType.UserChanged, "Смена пароля", user.Login);
        await db.SaveChangesAsync(cancellationToken);

        return session;
    }
}

internal sealed class ChangePasswordEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapPut("/profile/password", async (ChangePasswordRequest request, ChangePasswordHandler handler, HttpResponse response, IOptions<AuthOptions> options, CancellationToken cancellationToken) =>
        {
            var result = await handler.Handle(request, cancellationToken);

            if (result is AuthSession session)
            {
                AuthCookies.Write(response, session, options.Value);
            }

            return result.Map(_ => Result.Success).ToHttp();
        })
        .Validate<ChangePasswordRequest>()
        .RequireAuthorization()
        .WithTags("Сессия")
        .WithSummary("Смена своего пароля");
}
