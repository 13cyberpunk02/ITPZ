using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Audit;
using Itpz.Application.Common.Files;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Application.Features.Workspaces;
using Itpz.Domain.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Files;

public sealed record ListFilesQuery(Guid WorkspaceId);

public sealed class ListFilesHandler(IAppDbContext db, WorkspaceAccess access) : IQueryHandler<ListFilesQuery, IReadOnlyList<FileResponse>, Error>
{
    public async Task<Result<IReadOnlyList<FileResponse>, Error>> Handle(ListFilesQuery query, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(query.WorkspaceId, WorkspaceAccessLevel.Read, cancellationToken)).Failed(out var project, out Result<IReadOnlyList<FileResponse>, Error> failure))
        {
            return failure;
        }

        return await db.ProjectFiles
            .Where(file => file.ProjectId == project.Id)
            .OrderBy(file => file.RelativePath).ThenBy(file => file.Name)
            .Select(FileResponse.Projection)
            .ToListAsync(cancellationToken);
    }
}

internal sealed class ListFilesEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapGet("/workspaces/{id:guid}/files", (Guid id, ListFilesHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new ListFilesQuery(id), cancellationToken).ToHttp())
        .RequireAuthorization()
        .WithTags("Файлы")
        .WithSummary("Файлы проекта");
}
