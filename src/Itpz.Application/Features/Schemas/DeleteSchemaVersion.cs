using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Audit;
using Itpz.Application.Common.Auth;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Domain.Entities;
using Itpz.Application.Common.Schemas;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Schemas;

public sealed record DeleteSchemaVersionCommand(int Id);

public sealed class DeleteSchemaVersionHandler(IAppDbContext db, SchemaCatalog schemas, XslCatalog templates, AuditLog audit) : ICommandHandler<DeleteSchemaVersionCommand, Success, Error>
{
    public async Task<Result<Success, Error>> Handle(DeleteSchemaVersionCommand command, CancellationToken cancellationToken)
    {
        var version = await db.SchemaVersions
            .Where(candidate => candidate.Id == command.Id)
            // Проекты, переведённые с этой версии, тоже на ней: к ней их можно вернуть.
            .Select(candidate => new
            {
                candidate.Major,
                candidate.Minor,
                Projects = db.Projects.Count(project => project.SchemaVersionId == candidate.Id || (project.Backup != null && project.Backup.SchemaVersionId == candidate.Id)),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (version is null)
        {
            return SchemaErrors.VersionNotFound;
        }

        if (version.Projects > 0)
        {
            return SchemaErrors.VersionInUse($"{version.Major:D2}.{version.Minor:D2}", version.Projects);
        }

        await db.SchemaVersions.Where(candidate => candidate.Id == command.Id).ExecuteDeleteAsync(cancellationToken);
        audit.Write(AuditEventType.FormatChanged, "Удалена версия формата", $"{version.Major:D2}.{version.Minor:D2}");
        await db.SaveChangesAsync(cancellationToken);
        schemas.Invalidate(command.Id);
        templates.Invalidate(command.Id);

        return Result.Success;
    }
}

internal sealed class DeleteSchemaVersionEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapDelete("/formats/{id:int}", (int id, DeleteSchemaVersionHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new DeleteSchemaVersionCommand(id), cancellationToken).ToHttp())
        .RequireAuthorization(Policies.Admin)
        .WithTags("Форматы записки")
        .WithSummary("Удаление версии схемы")
        .WithDescription("Только если по версии нет проектов.");
}
