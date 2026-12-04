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
using Itpz.Application.Common.Paging;

namespace Itpz.Application.Features.Workspaces;

public enum WorkspaceScope
{
    /// <summary>Все доступные: свои, открытые и шаблоны (администратору - все).</summary>
    Available = 1,

    /// <summary>Только свои.</summary>
    Mine = 2,

    /// <summary>Чужие открытые.</summary>
    Shared = 3,

    /// <summary>Шаблоны.</summary>
    Templates = 4,
}

/// <param name="Search">Часть наименования или шифра.</param>
/// <param name="Trash">true - проекты в корзине.</param>
public sealed record ListWorkspacesQuery(
    string? Search = null,
    ProjectStatus? Status = null,
    ProjectType? Type = null,
    WorkspaceScope Scope = WorkspaceScope.Available,
    bool Trash = false,
    int Page = 1,
    int PageSize = 50);

public sealed class ListWorkspacesHandler(WorkspaceAccess access, ICurrentUser currentUser) : IQueryHandler<ListWorkspacesQuery, Paged<WorkspaceResponse>, Error>
{
    public async Task<Result<Paged<WorkspaceResponse>, Error>> Handle(ListWorkspacesQuery query, CancellationToken cancellationToken)
    {
        var userId = currentUser.Id;
        var projects = access.Visible().Where(project => (project.DeletedAt != null) == query.Trash);

        projects = query.Scope switch
        {
            WorkspaceScope.Mine => projects.Where(project => project.OwnerId == userId),
            WorkspaceScope.Shared => projects.Where(project => project.OwnerId != userId && project.IsPublic),
            WorkspaceScope.Templates => projects.Where(project => project.Status == ProjectStatus.Template),
            _ => projects,
        };

        if (query.Status is { } status)
        {
            projects = projects.Where(project => project.Status == status);
        }

        if (query.Type is { } type)
        {
            projects = projects.Where(project => project.Type == type);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim().ToLower();
            projects = projects.Where(project => project.Name.ToLower().Contains(search) || (project.Code != null && project.Code.ToLower().Contains(search)));
        }

        var page = await projects
            .OrderByDescending(project => project.UpdatedAt)
            .Select(WorkspaceResponse.Projection)
            .ToPagedAsync(query.Page, query.PageSize, cancellationToken);

        return page with { Items = [.. page.Items.Select(access.Decorate)] };
    }
}

internal sealed class ListWorkspacesEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapGet("/workspaces", ([AsParameters] ListWorkspacesQuery query, ListWorkspacesHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(query, cancellationToken).ToHttp())
        .RequireAuthorization()
        .WithTags("Проекты")
        .WithSummary("Список проектов");
}
