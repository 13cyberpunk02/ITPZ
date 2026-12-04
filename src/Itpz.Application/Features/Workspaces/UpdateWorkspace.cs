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

public sealed record UpdateWorkspaceRequest(string Name, string? Code, string? Comment, ProjectType Type, bool IsPublic) : IWorkspaceFields;

internal sealed class UpdateWorkspaceValidator : AbstractValidator<UpdateWorkspaceRequest>
{
    public UpdateWorkspaceValidator() => Include(new WorkspaceFieldsValidator());
}

public sealed record UpdateWorkspaceCommand(Guid Id, UpdateWorkspaceRequest Fields);

public sealed class UpdateWorkspaceHandler(IAppDbContext db, WorkspaceAccess access, WorkspaceLoader loader, AuditLog audit, TimeProvider time)
    : ICommandHandler<UpdateWorkspaceCommand, WorkspaceResponse, Error>
{
    public async Task<Result<WorkspaceResponse, Error>> Handle(UpdateWorkspaceCommand command, CancellationToken cancellationToken)
    {
        if ((await access.FindAsync(command.Id, WorkspaceAccessLevel.Edit, cancellationToken)).Failed(out var project, out Result<WorkspaceResponse, Error> failure))
        {
            return failure;
        }

        var fields = command.Fields;
        project.Name = fields.Name.Trim();
        project.Code = WorkspaceFieldsValidator.Clean(fields.Code);
        project.Comment = WorkspaceFieldsValidator.Clean(fields.Comment);
        project.Type = fields.Type;
        project.IsPublic = fields.IsPublic;
        project.UpdatedAt = time.GetUtcNow();

        audit.Write(AuditEventType.ProjectChanged, "Изменены данные проекта", project.Name, project.Code);
        await db.SaveChangesAsync(cancellationToken);

        return await loader.LoadAsync(project.Id, cancellationToken);
    }
}

internal sealed class UpdateWorkspaceEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapPut("/workspaces/{id:guid}", (Guid id, UpdateWorkspaceRequest request, UpdateWorkspaceHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new UpdateWorkspaceCommand(id, request), cancellationToken).ToHttp())
        .Validate<UpdateWorkspaceRequest>()
        .RequireAuthorization()
        .WithTags("Проекты")
        .WithSummary("Изменение данных проекта");
}
