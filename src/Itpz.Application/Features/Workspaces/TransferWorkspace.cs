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

public sealed record TransferWorkspaceRequest(Guid OwnerId);

public sealed record TransferWorkspaceCommand(Guid Id, Guid OwnerId);

/// <summary>Передача проекта другому пользователю (например, при увольнении сотрудника).</summary>
/// <remarks>Передать может владелец (свой проект) или администратор (любой).</remarks>
public sealed class TransferWorkspaceHandler(IAppDbContext db, WorkspaceAccess access, WorkspaceLoader loader, AuditLog audit, TimeProvider time)
    : ICommandHandler<TransferWorkspaceCommand, WorkspaceResponse, Error>
{
    public async Task<Result<WorkspaceResponse, Error>> Handle(TransferWorkspaceCommand command, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(command.Id, WorkspaceAccessLevel.Manage, cancellationToken)).Failed(out var project, out Result<WorkspaceResponse, Error> failure))
        {
            return failure;
        }

        if (await db.Users.Where(user => user.Id == command.OwnerId && user.IsActive).Select(user => new { user.LastName, user.FirstName }).FirstOrDefaultAsync(cancellationToken) is not { } owner)
        {
            return WorkspaceErrors.NewOwnerNotFound;
        }

        if (project.OwnerId != command.OwnerId)
        {
            project.OwnerId = command.OwnerId;
            project.UpdatedAt = time.GetUtcNow();
            audit.Write(AuditEventType.ProjectChanged, "Проект передан другому владельцу", project.Name, $"{owner.LastName} {owner.FirstName}");
            await db.SaveChangesAsync(cancellationToken);
        }

        return await loader.LoadAsync(project.Id, cancellationToken, evenIfHidden: true);
    }
}

internal sealed class TransferWorkspaceEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapPut("/workspaces/{id:guid}/owner", (Guid id, TransferWorkspaceRequest request, TransferWorkspaceHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new TransferWorkspaceCommand(id, request.OwnerId), cancellationToken).ToHttp())
        .RequireAuthorization()
        .WithTags("Проекты")
        .WithSummary("Передача проекта другому владельцу");
}
