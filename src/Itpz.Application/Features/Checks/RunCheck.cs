using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Audit;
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

public sealed record RunCheckCommand(Guid WorkspaceId);

/// <summary>Полная проверка записки по XSD. Доступна всем, кто видит проект: завершённый тоже можно проверить.</summary>
public sealed class RunCheckHandler(IAppDbContext db, WorkspaceAccess access, SchemaCatalog formats, CheckRunner runner, AuditLog audit)
    : ICommandHandler<RunCheckCommand, CheckReport, Error>
{
    public async Task<Result<CheckReport, Error>> Handle(RunCheckCommand command, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(command.WorkspaceId, WorkspaceAccessLevel.Read, cancellationToken, withNote: true)).Failed(out var project, out Result<CheckReport, Error> failure))
        {
            return failure;
        }

        var format = await formats.GetAsync(project.SchemaVersionId, cancellationToken)
            ?? throw new InvalidOperationException($"Нет версии формата {project.SchemaVersionId}");
        var report = await runner.RefreshAsync(project, NoteXml.Parse(project.Note.Content), format, cancellationToken);
        audit.Write(AuditEventType.CheckRun, "Проверка записки", project.Name, report.IsValid ? "ошибок нет" : $"ошибок: {report.Total}");
        await db.SaveChangesAsync(cancellationToken);

        return report;
    }
}

internal sealed class RunCheckEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapPost("/workspaces/{id:guid}/checks", (Guid id, RunCheckHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new RunCheckCommand(id), cancellationToken).ToHttp())
        .RequireAuthorization()
        .WithTags("Проверка")
        .WithSummary("Проверить записку по формату")
        .WithDescription("Результат сохраняется; после каждого сохранения раздела записка перепроверяется автоматически.");
}
