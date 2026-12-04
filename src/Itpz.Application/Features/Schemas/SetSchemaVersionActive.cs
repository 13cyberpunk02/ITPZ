using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Audit;
using Itpz.Application.Common.Auth;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Domain.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Schemas;

public sealed record SetSchemaVersionActiveRequest(bool IsActive);

public sealed record SetSchemaVersionActiveCommand(int Id, bool IsActive);

/// <summary>Выключенная версия остаётся у существующих проектов, но новые проекты по ней не создаются.</summary>
public sealed class SetSchemaVersionActiveHandler(IAppDbContext db, AuditLog audit) : ICommandHandler<SetSchemaVersionActiveCommand, Success, NotFound>
{
    public async Task<Result<Success, NotFound>> Handle(SetSchemaVersionActiveCommand command, CancellationToken cancellationToken)
    {
        var version = await db.SchemaVersions.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);

        if (version is null)
        {
            return SchemaErrors.VersionNotFound;
        }

        if (version.IsActive != command.IsActive)
        {
            version.IsActive = command.IsActive;
            audit.Write(AuditEventType.FormatChanged, command.IsActive ? "Версия формата включена для новых проектов" : "Версия формата выключена для новых проектов", version.Name);
            await db.SaveChangesAsync(cancellationToken);
        }

        return Result.Success;
    }
}

internal sealed class SetSchemaVersionActiveEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapPut("/formats/{id:int}/active", (int id, SetSchemaVersionActiveRequest request, SetSchemaVersionActiveHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new SetSchemaVersionActiveCommand(id, request.IsActive), cancellationToken).ToHttp())
        .RequireAuthorization(Policies.Admin)
        .WithTags("Форматы записки")
        .WithSummary("Включение или выключение версии схемы");
}
