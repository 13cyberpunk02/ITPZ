using System.Collections.Concurrent;
using System.Xml.Xsl;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Itpz.Application.Common.Schemas;

/// <summary>Скомпилированные XSL-шаблоны просмотра по версии формата (компиляция - один раз на версию).</summary>
public sealed class XslCatalog(IServiceScopeFactory scopes)
{
    private readonly ConcurrentDictionary<int, Lazy<Task<XslCompiledTransform?>>> cache = new();

    /// <returns>null - такой версии нет.</returns>
    public async Task<XslCompiledTransform?> GetAsync(int versionId, CancellationToken cancellationToken)
    {
        var entry = cache.GetOrAdd(versionId, id => new Lazy<Task<XslCompiledTransform?>>(() => LoadAsync(id)));

        try
        {
            var transform = await entry.Value.WaitAsync(cancellationToken);

            if (transform is null)
            {
                cache.TryRemove(new KeyValuePair<int, Lazy<Task<XslCompiledTransform?>>>(versionId, entry));
            }

            return transform;
        }
        catch (Exception) when (entry.Value.IsFaulted)
        {
            cache.TryRemove(new KeyValuePair<int, Lazy<Task<XslCompiledTransform?>>>(versionId, entry));
            throw;
        }
    }

    public void Invalidate(int versionId) => cache.TryRemove(versionId, out _);

    private async Task<XslCompiledTransform?> LoadAsync(int versionId)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        var xsl = await db.SchemaVersions.Where(version => version.Id == versionId).Select(version => version.Xsl).FirstOrDefaultAsync();

        if (xsl is null)
        {
            return null;
        }

        return XslCompiler.Compile(xsl) switch
        {
            XslCompiledTransform transform => transform,
            Error error => throw new InvalidOperationException($"XSL версии {versionId} не компилируется: {error.Message}"),
            ValidationFailed failed => throw new InvalidOperationException($"XSL версии {versionId} не компилируется: {string.Join("; ", failed.Errors?.SelectMany(pair => pair.Value) ?? [failed.Message])}"),
        };
    }
}
