using Itpz.Infrastructure.Background;
using Itpz.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Itpz.Tests.Journal;

/// <summary>Отдельная фабрика: тест переводит часы на год вперёд.</summary>
public sealed class RetentionTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<int> TotalAsync() =>
        (await (await (await factory.SignedInAsync()).GetAsync("/api/journal?pageSize=1", Ct)).JsonAsync()).GetProperty("total").GetInt32();

    [Fact]
    public async Task Cleanup_removes_journal_entries_older_than_retention_period()
    {
        var before = await TotalAsync();
        Assert.True(before > 0);

        var cleanup = factory.Services.GetServices<IHostedService>().OfType<CleanupService>().Single();
        await cleanup.RunOnceAsync(Ct);
        Assert.True(await TotalAsync() > before, "свежие записи остаются");

        factory.Time.Advance(TimeSpan.FromDays(CleanupService.DefaultJournalRetentionDays + 1));
        await cleanup.RunOnceAsync(Ct);

        // Остаётся только вход, сделанный для проверки.
        Assert.Equal(1, await TotalAsync());
    }
}
