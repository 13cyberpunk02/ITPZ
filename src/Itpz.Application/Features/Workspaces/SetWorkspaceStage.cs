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

public sealed record SetWorkspaceStageRequest(ProjectStatus Status);

internal sealed class SetWorkspaceStageValidator : AbstractValidator<SetWorkspaceStageRequest>
{
    public SetWorkspaceStageValidator() => RuleFor(request => request.Status).IsInEnum().WithName("Статус");
}

public sealed record SetWorkspaceStageCommand(Guid Id, ProjectStatus Status);

/// <summary>Завершение, возврат в работу (только администратор) и пометка шаблоном.</summary>
public sealed class SetWorkspaceStageHandler(IAppDbContext db, WorkspaceAccess access, ICurrentUser currentUser, WorkspaceLoader loader, AuditLog audit, TimeProvider time)
    : ICommandHandler<SetWorkspaceStageCommand, WorkspaceResponse, Error>
{
    public async Task<Result<WorkspaceResponse, Error>> Handle(SetWorkspaceStageCommand command, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(command.Id, WorkspaceAccessLevel.Manage, cancellationToken)).Failed(out var project, out Result<WorkspaceResponse, Error> failure))
        {
            return failure;
        }

        if (project.DeletedAt is not null)
        {
            return WorkspaceErrors.InTrash;
        }

        if (project.Status == ProjectStatus.Done && command.Status != ProjectStatus.Done && !currentUser.IsAdmin)
        {
            return WorkspaceErrors.ReopenAdminOnly;
        }

        if (project.Status != command.Status)
        {
            project.Status = command.Status;
            project.UpdatedAt = time.GetUtcNow();
            audit.Write(AuditEventType.ProjectChanged, StageTitle(command.Status), project.Name, project.Code);
            await db.SaveChangesAsync(cancellationToken);
        }

        return await loader.LoadAsync(project.Id, cancellationToken);
    }

    private static string StageTitle(ProjectStatus status) => status switch
    {
        ProjectStatus.Done => "Проект завершён",
        ProjectStatus.Template => "Проект стал шаблоном",
        _ => "Проект возвращён в работу",
    };
}

internal sealed class SetWorkspaceStageEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapPut("/workspaces/{id:guid}/stage", (Guid id, SetWorkspaceStageRequest request, SetWorkspaceStageHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new SetWorkspaceStageCommand(id, request.Status), cancellationToken).ToHttp())
        .Validate<SetWorkspaceStageRequest>()
        .RequireAuthorization()
        .WithTags("Проекты")
        .WithSummary("Смена статуса проекта")
        .WithDescription("Draft - в работе, Done - завершён (только чтение), Template - шаблон для новых проектов. Вернуть завершённый в работу может администратор.");
}
