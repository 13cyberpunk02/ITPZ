using FluentValidation;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Audit;
using Itpz.Application.Common.Auth;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Application.Common.Validation;
using Itpz.Domain.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Workspaces;

public sealed record GetWorkspaceQuery(Guid Id);

public sealed class GetWorkspaceHandler(WorkspaceLoader loader) : IQueryHandler<GetWorkspaceQuery, WorkspaceResponse, Error>
{
    public Task<Result<WorkspaceResponse, Error>> Handle(GetWorkspaceQuery query, CancellationToken cancellationToken) =>
        loader.LoadAsync(query.Id, cancellationToken);
}

internal sealed class GetWorkspaceEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapGet("/workspaces/{id:guid}", (Guid id, GetWorkspaceHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new GetWorkspaceQuery(id), cancellationToken).ToHttp())
        .RequireAuthorization()
        .WithTags("Проекты")
        .WithSummary("Проект");
}
