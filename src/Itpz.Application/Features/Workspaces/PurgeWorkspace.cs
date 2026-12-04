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
using Microsoft.Extensions.Logging;

namespace Itpz.Application.Features.Workspaces;

public sealed record PurgeWorkspaceCommand(Guid Id);

/// <summary>Окончательное удаление проекта из корзины вместе с запиской и ошибками проверки.</summary>
public sealed class PurgeWorkspaceHandler(IAppDbContext db, IFileStorage storage, AuditLog audit, ILogger<PurgeWorkspaceHandler> logger) : ICommandHandler<PurgeWorkspaceCommand, Success, Error>
{
    public async Task<Result<Success, Error>> Handle(PurgeWorkspaceCommand command, CancellationToken cancellationToken)
    {
        var project = await db.Projects
            .Where(candidate => candidate.Id == command.Id)
            .Select(candidate => new { candidate.Name, candidate.Code, candidate.DeletedAt })
            .FirstOrDefaultAsync(cancellationToken);

        if (project is null)
        {
            return WorkspaceErrors.NotFound;
        }

        if (project.DeletedAt is null)
        {
            return WorkspaceErrors.NotInTrash;
        }

        var files = await db.ProjectFiles
            .Where(file => file.ProjectId == command.Id)
            .Select(file => new { file.StorageKey, file.UploadId, Signatures = file.Signatures.Select(signature => signature.StorageKey).ToList() })
            .ToListAsync(cancellationToken);

        audit.Write(AuditEventType.ProjectDeleted, "Проект удалён окончательно", project.Name, project.Code);
        await db.SaveChangesAsync(cancellationToken);
        await db.Projects.Where(candidate => candidate.Id == command.Id).ExecuteDeleteAsync(cancellationToken);

        // Содержимое файлов - после удаления из базы; сбой хранилища не возвращает проект.
        try
        {
            foreach (var upload in files.Where(file => file.UploadId is not null))
            {
                await storage.AbortUploadAsync(upload.StorageKey, upload.UploadId!, CancellationToken.None);
            }

            await storage.DeleteAsync([.. files.SelectMany(file => file.Signatures.Prepend(file.StorageKey))], CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Не удалось удалить файлы проекта {Id} из хранилища", command.Id);
        }

        return Result.Success;
    }
}

internal sealed class PurgeWorkspaceEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapDelete("/workspaces/{id:guid}", (Guid id, PurgeWorkspaceHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new PurgeWorkspaceCommand(id), cancellationToken).ToHttp())
        .RequireAuthorization(Policies.Admin)
        .WithTags("Проекты")
        .WithSummary("Окончательное удаление проекта")
        .WithDescription("Только для проекта в корзине.");
}
