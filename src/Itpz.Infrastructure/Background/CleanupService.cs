using Microsoft.EntityFrameworkCore;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Features.Backups;
using Itpz.Domain.Entities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Itpz.Infrastructure.Persistence;

namespace Itpz.Infrastructure.Background;

/// <summary>
/// Периодическая очистка: просроченные и отозванные токены обновления, брошенные загрузки файлов
/// части брошенных восстановлений из резервной копии и записи журнала действий старше Journal:RetentionDays дней (0 - журнал не очищается).
/// </summary>
internal sealed class CleanupService(IServiceScopeFactory scopes, IConfiguration configuration, TimeProvider time, ILogger<CleanupService> logger) : BackgroundService
{
    public const int DefaultJournalRetentionDays = 365;

    private static readonly TimeSpan Interval = TimeSpan.FromHours(6);

    /// <summary>Отозванные токены держим сутки: по ним видно повторное использование.</summary>
    private static readonly TimeSpan RevokedRetention = TimeSpan.FromDays(1);

    /// <summary>Незавершённая загрузка файла старше двух суток считается брошенной.</summary>
    private static readonly TimeSpan AbandonedUpload = TimeSpan.FromDays(2);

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

        var storage = scope.ServiceProvider.GetRequiredService<IFileStorage>();
        await RemoveAbandonedUploadsAsync(db, storage, now - AbandonedUpload, cancellationToken);
        await RemoveAbandonedRestoresAsync(storage, now - AbandonedUpload, cancellationToken);

        var retentionDays = configuration.GetValue("Journal:RetentionDays", DefaultJournalRetentionDays);

        if (retentionDays > 0)
        {
            var before = now.AddDays(-retentionDays);
            var expired = await db.AuditEvents.Where(auditEvent => auditEvent.OccurredAt < before).ExecuteDeleteAsync(cancellationToken);

            if (expired > 0)
            {
                logger.LogInformation("Удалено записей журнала старше {Days} дн.: {Count}", retentionDays, expired);
            }
        }
    }

    /// <summary>Части резервных копий, восстановление из которых не завершили.</summary>
    private async Task RemoveAbandonedRestoresAsync(IFileStorage storage, DateTimeOffset startedBefore, CancellationToken cancellationToken)
    {
        var old = (await storage.ListAsync(Restores.Root, cancellationToken)).Where(item => item.Modified < startedBefore).Select(item => item.Key).ToList();

        if (old.Count > 0)
        {
            await storage.DeleteAsync(old, cancellationToken);
            logger.LogInformation("Удалено частей брошенных восстановлений из копии: {Count}", old.Count);
        }
    }

    private async Task RemoveAbandonedUploadsAsync(AppDbContext db, IFileStorage storage, DateTimeOffset startedBefore, CancellationToken cancellationToken)
    {
        var abandoned = await db.ProjectFiles
            .Where(file => file.Status == FileStatus.Uploading && file.CreatedAt < startedBefore)
            .ToListAsync(cancellationToken);

        foreach (var file in abandoned)
        {
            if (file.UploadId is { } uploadId)
            {
                await storage.AbortUploadAsync(file.StorageKey, uploadId, cancellationToken);
            }

            db.ProjectFiles.Remove(file);
        }

        if (abandoned.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Удалено брошенных загрузок файлов: {Count}", abandoned.Count);
        }
    }
}
