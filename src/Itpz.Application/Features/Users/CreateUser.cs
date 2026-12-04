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

public sealed record CreateUserRequest(
    string Login,
    string Password,
    string LastName,
    string FirstName,
    string? MiddleName,
    string? Email,
    string? Phone,
    UserRole Role = UserRole.User) : IUserFields;

internal sealed class CreateUserValidator : AbstractValidator<CreateUserRequest>
{
    public CreateUserValidator()
    {
        RuleFor(request => request.Login).Login().WithName("Логин");
        RuleFor(request => request.Password).Password().WithName("Пароль");
        Include(new UserFieldsValidator());
    }
}

public sealed class CreateUserHandler(IAppDbContext db, IPasswordHasher passwords, AuditLog audit, TimeProvider time) : ICommandHandler<CreateUserRequest, UserResponse, Conflict>
{
    public async Task<Result<UserResponse, Conflict>> Handle(CreateUserRequest command, CancellationToken cancellationToken)
    {
        var login = User.NormalizeLogin(command.Login);

        if (await db.Users.AnyAsync(user => user.Login == login, cancellationToken))
        {
            return UserErrors.LoginTaken(login);
        }

        var user = new User
        {
            Login = login,
            PasswordHash = passwords.Hash(command.Password),
            LastName = command.LastName.Trim(),
            FirstName = command.FirstName.Trim(),
            MiddleName = UserFieldsValidator.Clean(command.MiddleName),
            Email = UserFieldsValidator.Clean(command.Email),
            Phone = UserFieldsValidator.Clean(command.Phone),
            Role = command.Role,
            CreatedAt = time.GetUtcNow(),
        };

        db.Users.Add(user);
        audit.Write(AuditEventType.UserCreated, "Создан пользователь", user.Login, user.FullName);
        await db.SaveChangesAsync(cancellationToken);

        return UserResponse.From(user);
    }
}

internal sealed class CreateUserEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapPost("/users", (CreateUserRequest request, CreateUserHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(request, cancellationToken).ToHttp())
        .Validate<CreateUserRequest>()
        .RequireAuthorization(Policies.Admin)
        .WithTags("Пользователи")
        .WithSummary("Создание пользователя");
}
