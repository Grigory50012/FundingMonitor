using FundingMonitor.CurrentMarketData.IntegrationTests.Infrastructure;
using FundingMonitor.CurrentMarketData.Persistence;
using FundingMonitor.CurrentMarketData.PublishPendingEvents;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FundingMonitor.CurrentMarketData.IntegrationTests.Outbox;

[Collection("CurrentMarketDataPostgreSql")]
public sealed class OutboxCleanupTests(CurrentMarketDataPostgreSqlFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task DeleteProcessedAsync_RemovesOnlyPublishedMessagesOlderThanRetention()
    {
        await fixture.ResetAsync();
        var oldPublished = await SeedAsync(processedOnUtc: Now.AddDays(-8));
        var recentPublished = await SeedAsync(processedOnUtc: Now.AddDays(-6));
        var oldPending = await SeedAsync(processedOnUtc: null, occurredOnUtc: Now.AddDays(-30));
        var cleanup = new OutboxCleanupService(
            new DbContextFactory(fixture),
            Options.Create(new OutboxOptions { RetentionDays = 7 }),
            new FixedTimeProvider(Now),
            NullLogger<OutboxCleanupService>.Instance);

        var deleted = await cleanup.DeleteProcessedAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, deleted);
        await using var verification = await fixture.CreateDbContextAsync();
        var remaining = await verification.OutboxMessages.AsNoTracking()
            .Select(message => message.Id)
            .ToListAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain(oldPublished, remaining);
        Assert.Contains(recentPublished, remaining);
        Assert.Contains(oldPending, remaining);
    }

    private async Task<Guid> SeedAsync(DateTimeOffset? processedOnUtc, DateTimeOffset? occurredOnUtc = null)
    {
        var message = new OutboxMessage
        {
            Id = Guid.NewGuid(),
            Exchange = "Binance",
            Symbol = "BTC-USDT",
            OccurredOnUtc = occurredOnUtc ?? processedOnUtc ?? Now,
            ProcessedOnUtc = processedOnUtc
        };
        await fixture.SeedOutboxAsync(message);
        return message.Id;
    }

    private sealed class DbContextFactory(CurrentMarketDataPostgreSqlFixture fixture)
        : IDbContextFactory<CurrentMarketDataDbContext>
    {
        public CurrentMarketDataDbContext CreateDbContext() =>
            fixture.CreateDbContextAsync().GetAwaiter().GetResult();

        public Task<CurrentMarketDataDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            fixture.CreateDbContextAsync();
    }
}
