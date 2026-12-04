using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Results;
using Itpz.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Workspaces;

public enum WorkspaceAccessLevel
{
    /// <summary>Просмотр: владелец, администратор, все - для открытых проектов и шаблонов.</summary>
    Read = 1,

    /// <summary>Управление (корзина, статус, доступ): владелец или администратор.</summary>
    Manage = 2,

    /// <summary>Правка данных и записки: как управление, но проект в работе и не в корзине.</summary>
    Edit = 3,
}

/// <summary>Права текущего пользователя на проекты. Единое место правил доступа для всех срезов.</summary>
public sealed class WorkspaceAccess(IAppDbContext db, ICurrentUser currentUser)
{
    /// <summary>Проекты, которые пользователь может видеть.</summary>
    public IQueryable<Project> Visible()
    {
        if (currentUser.IsAdmin)
        {
            return db.Projects;
        }

        var userId = currentUser.Id;

        return db.Projects.Where(project =>
            project.OwnerId == userId ||
            (project.DeletedAt == null && (project.IsPublic || project.Status == ProjectStatus.Template)));
    }

    public async Task<Result<Project, Error>> FindAsync(Guid id, WorkspaceAccessLevel level, CancellationToken cancellationToken, bool withNote = false)
    {
        var projects = Visible();

        if (withNote)
        {
            projects = projects.Include(project => project.Note);
        }

        if (await projects.FirstOrDefaultAsync(project => project.Id == id, cancellationToken) is not { } project)
        {
            return WorkspaceErrors.NotFound;
        }

        return Check(project, level) is { } error ? error : project;
    }

    public bool CanManage(Guid ownerId) => currentUser.IsAdmin || ownerId == currentUser.Id;

    public bool CanEdit(Guid ownerId, ProjectStatus status, DateTimeOffset? deletedAt) =>
        CanManage(ownerId) && status != ProjectStatus.Done && deletedAt is null;

    /// <summary>Флаги прав для ответа клиенту (какие кнопки показывать).</summary>
    public WorkspaceResponse Decorate(WorkspaceResponse response) => response with
    {
        CanManage = CanManage(response.Owner.Id),
        CanEdit = CanEdit(response.Owner.Id, response.Status, response.DeletedAt),
    };

    private Error? Check(Project project, WorkspaceAccessLevel level)
    {
        if (level == WorkspaceAccessLevel.Read)
        {
            return null;
        }

        if (!CanManage(project.OwnerId))
        {
            return WorkspaceErrors.NotOwner;
        }

        if (level == WorkspaceAccessLevel.Edit)
        {
            if (project.DeletedAt is not null)
            {
                return WorkspaceErrors.InTrash;
            }

            if (project.Status == ProjectStatus.Done)
            {
                return WorkspaceErrors.IsDone;
            }
        }

        return null;
    }
}
