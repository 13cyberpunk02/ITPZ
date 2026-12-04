using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Auth;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Users;

/// <summary>Коллега для выбора (например, нового владельца проекта): только имя и логин, без контактов.</summary>
public sealed record PersonResponse(Guid Id, string Name, string Login);

/// <param name="Search">Часть ФИО или логина.</param>
public sealed record ListPeopleQuery(string? Search = null);

/// <summary>Активные пользователи для выбора - доступно всем, кто вошёл.</summary>
public sealed class ListPeopleHandler(IAppDbContext db) : IQueryHandler<ListPeopleQuery, IReadOnlyList<PersonResponse>, Error>
{
    public const int Limit = 20;

    public async Task<Result<IReadOnlyList<PersonResponse>, Error>> Handle(ListPeopleQuery query, CancellationToken cancellationToken)
    {
        var users = db.Users.Where(user => user.IsActive);

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim().ToLower();
            users = users.Where(user =>
                user.Login.Contains(search) ||
                user.LastName.ToLower().Contains(search) ||
                user.FirstName.ToLower().Contains(search) ||
                (user.MiddleName != null && user.MiddleName.ToLower().Contains(search)));
        }

        return await users
            .OrderBy(user => user.LastName).ThenBy(user => user.FirstName)
            .Take(Limit)
            .Select(user => new PersonResponse(user.Id, user.LastName + " " + user.FirstName + (user.MiddleName != null ? " " + user.MiddleName : ""), user.Login))
            .ToListAsync(cancellationToken);
    }
}

internal sealed class ListPeopleEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapGet("/people", ([AsParameters] ListPeopleQuery query, ListPeopleHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(query, cancellationToken).ToHttp())
        .RequireAuthorization()
        .WithTags("Участники")
        .WithSummary("Коллеги для выбора: ФИО и логин");
}
