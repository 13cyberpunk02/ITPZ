using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Itpz.Infrastructure.Persistence;

namespace Itpz.Infrastructure.Background;

/// <summary>
/// Периодическая очистка: просроченные и отозванные токены обновления.
/// Сюда же добавятся корзина проектов и непривязанные объекты в хранилище.
/// </summary>
internal sealed class CleanupService(IServiceScopeFactory scopes, TimeProvider time, ILogger<CleanupService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(6);

    /// <summary>Отозванные токены держим сутки: по ним видно повторное использование.</summary>
    private static readonly TimeSpan RevokedRetention = TimeSpan.FromDays(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, time);

        do
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Ошибка фоновой очистки");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = time.GetUtcNow();
        var revokedBefore = now - RevokedRetention;

        var removed = await db.RefreshTokens
            .Where(token => token.ExpiresAt < now || token.RevokedAt < revokedBefore)
            .ExecuteDeleteAsync(cancellationToken);

        if (removed > 0)
        {
            logger.LogInformation("Удалено устаревших токенов обновления: {Count}", removed);
        }
    }
}
