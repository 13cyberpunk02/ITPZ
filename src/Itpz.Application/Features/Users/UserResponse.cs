using System.Linq.Expressions;
using Itpz.Domain.Entities;

namespace Itpz.Application.Features.Users;

public sealed record UserResponse(
    Guid Id,
    string Login,
    string LastName,
    string FirstName,
    string? MiddleName,
    string? Email,
    string? Phone,
    UserRole Role,
    bool IsActive,
    DateTimeOffset CreatedAt)
{
    public string FullName => string.Join(' ', new[] { LastName, FirstName, MiddleName }.Where(part => !string.IsNullOrWhiteSpace(part)));

    /// <summary>Проекция для запросов EF (выбираются только нужные столбцы).</summary>
    public static readonly Expression<Func<User, UserResponse>> Projection = user =>
        new UserResponse(user.Id, user.Login, user.LastName, user.FirstName, user.MiddleName, user.Email, user.Phone, user.Role, user.IsActive, user.CreatedAt);

    public static UserResponse From(User user) =>
        new(user.Id, user.Login, user.LastName, user.FirstName, user.MiddleName, user.Email, user.Phone, user.Role, user.IsActive, user.CreatedAt);
}
