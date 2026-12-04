using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Application.Features.Users;

namespace Itpz.Application.Features.Auth;

public sealed record GetMeQuery;

public sealed class GetMeHandler(IAppDbContext db, ICurrentUser currentUser) : IQueryHandler<GetMeQuery, UserResponse, Unauthorized>
{
    public async Task<Result<UserResponse, Unauthorized>> Handle(GetMeQuery query, CancellationToken cancellationToken)
    {
        var user = await db.Users
            .Where(candidate => candidate.Id == currentUser.Id && candidate.IsActive)
            .Select(UserResponse.Projection)
            .FirstOrDefaultAsync(cancellationToken);

        return user is null ? new Unauthorized("Учётная запись недоступна. Войдите снова.") : user;
    }
}

internal sealed class GetMeEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapGet("/session", (GetMeHandler handler, CancellationToken cancellationToken) => handler.Handle(new GetMeQuery(), cancellationToken).ToHttp())
        .RequireAuthorization()
        .WithTags("Сессия")
        .WithSummary("Текущий пользователь");
}
