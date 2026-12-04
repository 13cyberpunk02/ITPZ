using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Application.Common.Schemas;
using Itpz.Application.Features.Content;
using Itpz.Application.Features.Workspaces;
using Itpz.Domain.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Checks;

public sealed record GetCheckQuery(Guid WorkspaceId);

public sealed class GetCheckHandler(IAppDbContext db, WorkspaceAccess access) : IQueryHandler<GetCheckQuery, CheckReport, Error>
{
    public async Task<Result<CheckReport, Error>> Handle(GetCheckQuery query, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(query.WorkspaceId, WorkspaceAccessLevel.Read, cancellationToken)).Failed(out var project, out Result<CheckReport, Error> failure))
        {
            return failure;
        }

        var problems = await db.ValidationErrors
            .Where(error => error.ProjectId == project.Id)
            .OrderBy(error => error.Id)
            .Select(error => new CheckProblem(error.Path, error.Section, error.SectionLabel, error.Message))
            .ToListAsync(cancellationToken);

        return new CheckReport(project.ValidatedAt, project.ValidatedAt is not null && problems.Count == 0, problems.Count, problems);
    }
}

internal sealed class GetCheckEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapGet("/workspaces/{id:guid}/checks", (Guid id, GetCheckHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new GetCheckQuery(id), cancellationToken).ToHttp())
        .RequireAuthorization()
        .WithTags("Проверка")
        .WithSummary("Результат последней проверки");
}
