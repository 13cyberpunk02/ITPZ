using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Schemas;

/// <param name="Active">true - только включённые (для создания проектов), null - все.</param>
public sealed record ListSchemaVersionsQuery(bool? Active = null);

public sealed class ListSchemaVersionsHandler(IAppDbContext db) : IQueryHandler<ListSchemaVersionsQuery, IReadOnlyList<SchemaVersionResponse>, Error>
{
    public async Task<Result<IReadOnlyList<SchemaVersionResponse>, Error>> Handle(ListSchemaVersionsQuery query, CancellationToken cancellationToken)
    {
        var versions = db.SchemaVersions.AsQueryable();

        if (query.Active is { } active)
        {
            versions = versions.Where(version => version.IsActive == active);
        }

        var list = await versions
            .OrderByDescending(version => version.Major).ThenByDescending(version => version.Minor)
            .Select(version => new
            {
                version.Id,
                version.Major,
                version.Minor,
                version.IsActive,
                version.AddedAt,
                Projects = db.Projects.Count(project => project.SchemaVersionId == version.Id),
            })
            .ToListAsync(cancellationToken);

        return list.Select(version => new SchemaVersionResponse(version.Id, $"{version.Major:D2}.{version.Minor:D2}", version.Major, version.Minor, version.IsActive, version.AddedAt, version.Projects)).ToList();
    }
}

internal sealed class ListSchemaVersionsEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapGet("/formats", ([AsParameters] ListSchemaVersionsQuery query, ListSchemaVersionsHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(query, cancellationToken).ToHttp())
        .RequireAuthorization()
        .WithTags("Форматы записки")
        .WithSummary("Версии схемы пояснительной записки");
}
