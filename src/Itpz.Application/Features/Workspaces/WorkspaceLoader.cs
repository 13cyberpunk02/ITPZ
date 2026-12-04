using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Results;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Workspaces;

/// <summary>Чтение проекта для ответа (с владельцем, версией формата и правами).</summary>
public sealed class WorkspaceLoader(IAppDbContext db, WorkspaceAccess access)
{
    /// <param name="evenIfHidden">
    /// Прочитать и проект, который текущий пользователь больше не видит (только что передал свой закрытый проект коллеге).
    /// </param>
    public async Task<Result<WorkspaceResponse, Error>> LoadAsync(Guid id, CancellationToken cancellationToken, bool evenIfHidden = false)
    {
        var response = await (evenIfHidden ? db.Projects : access.Visible())
            .Where(project => project.Id == id)
            .Select(WorkspaceResponse.Projection)
            .FirstOrDefaultAsync(cancellationToken);

        return response is null ? WorkspaceErrors.NotFound : access.Decorate(response);
    }
}
