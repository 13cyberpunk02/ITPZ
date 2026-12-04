using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Itpz.Infrastructure.Storage;

/// <summary>Создание бакета при запуске. Хранилище может подниматься дольше API - несколько попыток с паузой.</summary>
public static class StorageInitializer
{
    private const int Attempts = 30;

    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(2);

    public static async Task InitializeAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        var storage = services.GetRequiredService<S3FileStorage>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(StorageInitializer));

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await storage.EnsureBucketAsync(cancellationToken);
                return;
            }
            catch (Exception exception) when (attempt < Attempts && exception is not OperationCanceledException)
            {
                logger.LogWarning("Хранилище файлов пока недоступно (попытка {Attempt}): {Error}", attempt, exception.Message);
                await Task.Delay(Pause, cancellationToken);
            }
        }
    }
}
