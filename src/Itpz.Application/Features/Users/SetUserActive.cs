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
using Itpz.Domain.Entities;

namespace Itpz.Application.Features.Users;

public sealed record SetUserActiveRequest(bool IsActive);

public sealed record SetUserActiveCommand(Guid Id, bool IsActive);

/// <summary>Блокировка и разблокировка. При блокировке все сессии пользователя отзываются.</summary>
public sealed class SetUserActiveHandler(IAppDbContext db, ICurrentUser currentUser, AuditLog audit, TimeProvider time) : ICommandHandler<SetUserActiveCommand, UserResponse, Error>
{
    public async Task<Result<UserResponse, Error>> Handle(SetUserActiveCommand command, CancellationToken cancellationToken)
    {
        var user = await db.Users.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);

        if (user is null)
        {
            return UserErrors.NotFound;
        }

        if (!command.IsActive && user.Id == currentUser.Id)
        {
            return UserErrors.CannotBlockSelf;
        }

        if (user.IsActive != command.IsActive)
        {
            user.IsActive = command.IsActive;

            if (!command.IsActive)
            {
                await db.RefreshTokens
                    .Where(token => token.UserId == user.Id && token.RevokedAt == null)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedAt, time.GetUtcNow()), cancellationToken);
            }

            audit.Write(AuditEventType.UserStatusChanged, command.IsActive ? "Пользователь разблокирован" : "Пользователь заблокирован", user.Login, user.FullName);
            await db.SaveChangesAsync(cancellationToken);
        }

        return UserResponse.From(user);
    }
}

internal sealed class SetUserActiveEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapPut("/users/{id:guid}/active", (Guid id, SetUserActiveRequest request, SetUserActiveHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new SetUserActiveCommand(id, request.IsActive), cancellationToken).ToHttp())
        .RequireAuthorization(Policies.Admin)
        .WithTags("Пользователи")
        .WithSummary("Блокировка или разблокировка пользователя");
}
