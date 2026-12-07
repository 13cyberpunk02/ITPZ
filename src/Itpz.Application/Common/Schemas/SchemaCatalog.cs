using System.Collections.Concurrent;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Itpz.Application.Common.Schemas;

/// <summary>
/// Скомпилированные схемы по идентификатору версии. Компиляция XSD (~0,5 МБ) выполняется один раз на версию;
/// параллельные запросы ждут одну и ту же компиляцию.
/// </summary>
public sealed class SchemaCatalog(IServiceScopeFactory scopes)
{
    private readonly ConcurrentDictionary<int, Lazy<Task<SchemaModel?>>> cache = new();

    /// <returns>null - такой версии нет.</returns>
    public async Task<SchemaModel?> GetAsync(int versionId, CancellationToken cancellationToken)
    {
        var entry = cache.GetOrAdd(versionId, id => new Lazy<Task<SchemaModel?>>(() => LoadAsync(id)));

        try
        {
            var model = await entry.Value.WaitAsync(cancellationToken);

            if (model is null)
            {
                cache.TryRemove(new KeyValuePair<int, Lazy<Task<SchemaModel?>>>(versionId, entry));
            }

            return model;
        }
        catch (Exception) when (entry.Value.IsFaulted)
        {
            cache.TryRemove(new KeyValuePair<int, Lazy<Task<SchemaModel?>>>(versionId, entry));
            throw;
        }
    }

    public void Invalidate(int versionId) => cache.TryRemove(versionId, out _);

    /// <summary>Версии берут недостающие подписи друг у друга: после загрузки или удаления версии пересобрать все.</summary>
    public void InvalidateAll() => cache.Clear();

    private async Task<SchemaModel?> LoadAsync(int versionId)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        var xsd = await db.SchemaVersions.Where(version => version.Id == versionId).Select(version => version.Xsd).FirstOrDefaultAsync();

        if (xsd is null)
        {
            return null;
        }

        // Недостающие подписи - из других версий, сначала из более новых.
        var donors = await db.SchemaVersions
            .Where(version => version.Id != versionId)
            .OrderByDescending(version => version.Major).ThenByDescending(version => version.Minor)
            .Select(version => version.Xsd)
            .ToListAsync();
        xsd = SchemaLabels.Enrich(xsd, donors);

        // Схема проверялась при загрузке; ошибка здесь - повреждение данных, а не ввод пользователя.
        return SchemaCompiler.Compile(xsd) switch
        {
            SchemaModel model => model,
            Error error => throw new InvalidOperationException($"Схема версии {versionId} не компилируется: {error.Message}"),
            ValidationFailed failed => throw new InvalidOperationException($"Схема версии {versionId} не компилируется: {string.Join("; ", failed.Errors?.SelectMany(pair => pair.Value) ?? [failed.Message])}"),
        };
    }
}
