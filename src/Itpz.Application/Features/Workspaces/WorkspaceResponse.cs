using System.Linq.Expressions;
using Itpz.Domain.Entities;

namespace Itpz.Application.Features.Workspaces;

public sealed record WorkspaceOwner(Guid Id, string Name);

/// <param name="Version">Номер версии формата, например «01.07».</param>
public sealed record WorkspaceFormat(int Id, string Version);

/// <param name="ErrorCount">Ошибок при последней проверке (0 - если не проверялся или ошибок нет, см. ValidatedAt).</param>
/// <param name="CanEdit">Можно менять данные и записку.</param>
/// <param name="CanManage">Можно завершать, удалять в корзину, открывать доступ.</param>
/// <param name="UpgradedFrom">Версия формата до последнего перевода, пока его можно отменить; null - не переводился.</param>
public sealed record WorkspaceResponse(
    Guid Id,
    string Name,
    string? Code,
    string? Comment,
    ProjectType Type,
    ProjectStatus Status,
    bool IsPublic,
    WorkspaceOwner Owner,
    WorkspaceFormat Format,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ValidatedAt,
    DateTimeOffset? DeletedAt,
    int ErrorCount,
    bool CanEdit = false,
    bool CanManage = false,
    WorkspaceFormat? UpgradedFrom = null)
{
    public static readonly Expression<Func<Project, WorkspaceResponse>> Projection = project => new WorkspaceResponse(
        project.Id,
        project.Name,
        project.Code,
        project.Comment,
        project.Type,
        project.Status,
        project.IsPublic,
        new WorkspaceOwner(project.OwnerId, project.Owner.LastName + " " + project.Owner.FirstName),
        new WorkspaceFormat(project.SchemaVersionId, project.SchemaVersion.Major.ToString("00") + "." + project.SchemaVersion.Minor.ToString("00")),
        project.CreatedAt,
        project.UpdatedAt,
        project.ValidatedAt,
        project.DeletedAt,
        project.ValidationErrors.Count(),
        false,
        false,
        project.Backup == null
            ? null
            : new WorkspaceFormat(project.Backup.SchemaVersionId, project.Backup.SchemaVersion.Major.ToString("00") + "." + project.Backup.SchemaVersion.Minor.ToString("00")));
}
