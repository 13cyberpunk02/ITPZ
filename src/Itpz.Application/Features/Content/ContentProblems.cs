using Itpz.Application.Common.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Content;

internal static class ContentProblems
{
    /// <summary>Сохранённые ошибки раздела и всех вложенных в него.</summary>
    public static async Task<IReadOnlyList<(string Section, string Path, string Message)>> UnderAsync(IAppDbContext db, Guid projectId, string path, CancellationToken cancellationToken)
    {
        var prefix = path + "/";
        var rows = await db.ValidationErrors
            .Where(error => error.ProjectId == projectId && (error.Section == path || error.Section.StartsWith(prefix)))
            .OrderBy(error => error.Id)
            .Select(error => new { error.Section, error.Path, error.Message })
            .ToListAsync(cancellationToken);

        return [.. rows.Select(row => (row.Section, row.Path, row.Message))];
    }
}
