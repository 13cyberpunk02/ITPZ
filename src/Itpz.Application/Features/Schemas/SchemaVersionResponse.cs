namespace Itpz.Application.Features.Schemas;

/// <param name="Version">«01.07».</param>
/// <param name="CanDelete">Удалить можно, только если по версии нет проектов.</param>
public sealed record SchemaVersionResponse(int Id, string Version, int Major, int Minor, bool IsActive, DateTimeOffset AddedAt, int ProjectCount)
{
    public bool CanDelete => ProjectCount == 0;
}
