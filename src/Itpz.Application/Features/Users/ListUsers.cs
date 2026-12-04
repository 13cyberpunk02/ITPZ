using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Auth;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Paging;
using Itpz.Application.Common.Results;

namespace Itpz.Application.Features.Users;

/// <param name="Search">Часть логина, ФИО или e-mail.</param>
/// <param name="Active">true - только активные, false - только заблокированные, null - все.</param>
public sealed record ListUsersQuery(string? Search = null, bool? Active = null, int Page = 1, int PageSize = 50);

public sealed class ListUsersHandler(IAppDbContext db) : IQueryHandler<ListUsersQuery, Paged<UserResponse>, Error>
{
    public async Task<Result<Paged<UserResponse>, Error>> Handle(ListUsersQuery query, CancellationToken cancellationToken)
    {
        var users = db.Users.AsQueryable();

        if (query.Active is { } active)
        {
            users = users.Where(user => user.IsActive == active);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim().ToLower();
            users = users.Where(user =>
                user.Login.Contains(search) ||
                user.LastName.ToLower().Contains(search) ||
                user.FirstName.ToLower().Contains(search) ||
                (user.MiddleName != null && user.MiddleName.ToLower().Contains(search)) ||
                (user.Email != null && user.Email.ToLower().Contains(search)));
        }

        return await users
            .OrderBy(user => user.LastName).ThenBy(user => user.FirstName).ThenBy(user => user.Login)
            .Select(UserResponse.Projection)
            .ToPagedAsync(query.Page, query.PageSize, cancellationToken);
    }
}

internal sealed class ListUsersEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapGet("/users", ([AsParameters] ListUsersQuery query, ListUsersHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(query, cancellationToken).ToHttp())
        .RequireAuthorization(Policies.Admin)
        .WithTags("Пользователи")
        .WithSummary("Список пользователей");
}
