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

public sealed record TrashWorkspaceCommand(Guid Id, bool Restore);

/// <summary>Корзина: проект скрывается из списков, но его можно восстановить.</summary>
public sealed class TrashWorkspaceHandler(IAppDbContext db, WorkspaceAccess access, AuditLog audit, TimeProvider time)
    : ICommandHandler<TrashWorkspaceCommand, Success, Error>
{
    public async Task<Result<Success, Error>> Handle(TrashWorkspaceCommand command, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(command.Id, WorkspaceAccessLevel.Manage, cancellationToken)).Failed(out var project, out Result<Success, Error> failure))
        {
            return failure;
        }

        var inTrash = project.DeletedAt is not null;

        if (inTrash != command.Restore)
        {
            return Result.Success;
        }

        project.DeletedAt = command.Restore ? null : time.GetUtcNow();
        audit.Write(command.Restore ? AuditEventType.ProjectChanged : AuditEventType.ProjectDeleted,
            command.Restore ? "Проект восстановлен из корзины" : "Проект перемещён в корзину", project.Name, project.Code);
        await db.SaveChangesAsync(cancellationToken);

        return Result.Success;
    }
}

internal sealed class TrashWorkspaceEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api)
    {
        api.MapPost("/workspaces/{id:guid}/trash", (Guid id, TrashWorkspaceHandler handler, CancellationToken cancellationToken) =>
                handler.Handle(new TrashWorkspaceCommand(id, Restore: false), cancellationToken).ToHttp())
            .RequireAuthorization()
            .WithTags("Проекты")
            .WithSummary("Переместить проект в корзину");

        api.MapPost("/workspaces/{id:guid}/restore", (Guid id, TrashWorkspaceHandler handler, CancellationToken cancellationToken) =>
                handler.Handle(new TrashWorkspaceCommand(id, Restore: true), cancellationToken).ToHttp())
            .RequireAuthorization()
            .WithTags("Проекты")
            .WithSummary("Восстановить проект из корзины");
    }
}
