using Itpz.Application.Common.Results;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Workspaces;

/// <summary>Чтение проекта для ответа (с владельцем, версией формата и правами).</summary>
public sealed class WorkspaceLoader(WorkspaceAccess access)
{
    public async Task<Result<WorkspaceResponse, Error>> LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        var response = await access.Visible()
            .Where(project => project.Id == id)
            .Select(WorkspaceResponse.Projection)
            .FirstOrDefaultAsync(cancellationToken);

        return response is null ? WorkspaceErrors.NotFound : access.Decorate(response);
    }
}
