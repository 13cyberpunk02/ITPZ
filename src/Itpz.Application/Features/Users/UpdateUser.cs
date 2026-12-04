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

public sealed record UpdateUserRequest(string LastName, string FirstName, string? MiddleName, string? Email, string? Phone, UserRole Role) : IUserFields;

public sealed record UpdateUserCommand(Guid Id, UpdateUserRequest Data);

internal sealed class UpdateUserValidator : AbstractValidator<UpdateUserRequest>
{
    public UpdateUserValidator() => Include(new UserFieldsValidator());
}

public sealed class UpdateUserHandler(IAppDbContext db, ICurrentUser currentUser, AuditLog audit) : ICommandHandler<UpdateUserCommand, UserResponse, Error>
{
    public async Task<Result<UserResponse, Error>> Handle(UpdateUserCommand command, CancellationToken cancellationToken)
    {
        var user = await db.Users.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);

        if (user is null)
        {
            return UserErrors.NotFound;
        }

        var data = command.Data;

        if (user.Id == currentUser.Id && user.Role == UserRole.Admin && data.Role != UserRole.Admin)
        {
            return UserErrors.CannotDemoteSelf;
        }

        user.LastName = data.LastName.Trim();
        user.FirstName = data.FirstName.Trim();
        user.MiddleName = UserFieldsValidator.Clean(data.MiddleName);
        user.Email = UserFieldsValidator.Clean(data.Email);
        user.Phone = UserFieldsValidator.Clean(data.Phone);
        user.Role = data.Role;

        audit.Write(AuditEventType.UserChanged, "Изменён пользователь", user.Login, user.FullName);
        await db.SaveChangesAsync(cancellationToken);

        return UserResponse.From(user);
    }
}

internal sealed class UpdateUserEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapPut("/users/{id:guid}", (Guid id, UpdateUserRequest request, UpdateUserHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new UpdateUserCommand(id, request), cancellationToken).ToHttp())
        .Validate<UpdateUserRequest>()
        .RequireAuthorization(Policies.Admin)
        .WithTags("Пользователи")
        .WithSummary("Изменение пользователя");
}
