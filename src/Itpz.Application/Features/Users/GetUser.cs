using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Auth;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;

namespace Itpz.Application.Features.Users;

public sealed record GetUserQuery(Guid Id);

public sealed class GetUserHandler(IAppDbContext db) : IQueryHandler<GetUserQuery, UserResponse, NotFound>
{
    public async Task<Result<UserResponse, NotFound>> Handle(GetUserQuery query, CancellationToken cancellationToken)
    {
        var user = await db.Users.Where(candidate => candidate.Id == query.Id).Select(UserResponse.Projection).FirstOrDefaultAsync(cancellationToken);

        return user is null ? UserErrors.NotFound : user;
    }
}

internal sealed class GetUserEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapGet("/users/{id:guid}", (Guid id, GetUserHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new GetUserQuery(id), cancellationToken).ToHttp())
        .RequireAuthorization(Policies.Admin)
        .WithTags("Пользователи")
        .WithSummary("Пользователь");
}
