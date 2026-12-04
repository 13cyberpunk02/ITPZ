using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Audit;
using Itpz.Application.Common.Auth;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Application.Common.Validation;
using Itpz.Domain.Entities;

namespace Itpz.Application.Features.Users;

public sealed record ResetUserPasswordRequest(string NewPassword);

public sealed record ResetUserPasswordCommand(Guid Id, string NewPassword);

internal sealed class ResetUserPasswordValidator : AbstractValidator<ResetUserPasswordRequest>
{
    public ResetUserPasswordValidator() => RuleFor(request => request.NewPassword).Password().WithName("Новый пароль");
}

/// <summary>Администратор задаёт новый пароль; все сессии пользователя завершаются.</summary>
public sealed class ResetUserPasswordHandler(IAppDbContext db, IPasswordHasher passwords, AuditLog audit, TimeProvider time) : ICommandHandler<ResetUserPasswordCommand, Success, NotFound>
{
    public async Task<Result<Success, NotFound>> Handle(ResetUserPasswordCommand command, CancellationToken cancellationToken)
    {
        var user = await db.Users.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);

        if (user is null)
        {
            return UserErrors.NotFound;
        }

        user.PasswordHash = passwords.Hash(command.NewPassword);
        await db.RefreshTokens
            .Where(token => token.UserId == user.Id && token.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedAt, time.GetUtcNow()), cancellationToken);
        audit.Write(AuditEventType.UserChanged, "Администратор сменил пароль", user.Login, user.FullName);
        await db.SaveChangesAsync(cancellationToken);

        return Result.Success;
    }
}

internal sealed class ResetUserPasswordEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapPut("/users/{id:guid}/password", (Guid id, ResetUserPasswordRequest request, ResetUserPasswordHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new ResetUserPasswordCommand(id, request.NewPassword), cancellationToken).ToHttp())
        .Validate<ResetUserPasswordRequest>()
        .RequireAuthorization(Policies.Admin)
        .WithTags("Пользователи")
        .WithSummary("Новый пароль пользователя");
}
