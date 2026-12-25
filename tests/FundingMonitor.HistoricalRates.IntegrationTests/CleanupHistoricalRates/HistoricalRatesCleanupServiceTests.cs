using FundingMonitor.HistoricalRates.CleanupHistoricalRates;
using FundingMonitor.HistoricalRates.IntegrationTests.Infrastructure;
using FundingMonitor.HistoricalRates.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace FundingMonitor.HistoricalRates.IntegrationTests.CleanupHistoricalRates;

[Collection("HistoricalRatesPostgreSql")]
public sealed class HistoricalRatesCleanupServiceTests(HistoricalRatesPostgreSqlFixture fixture) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await fixture.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task ScheduledRun_DeletesOnlyPaymentsOlderThanTheRetention()
    {
        var token = TestContext.Current.CancellationToken;
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero));
        // Days of margin around the 90-day cutoff: waiting for the run below may take the clock several days ahead.
        var expired = clock.GetUtcNow().AddDays(-91);
        var kept = clock.GetUtcNow().AddDays(-60);
        await using (var seed = await fixture.CreateDbContextAsync())
        {
            seed.HistoricalFundingRates.AddRange(Payment(expired), Payment(kept));
            await seed.SaveChangesAsync(token);
        }
        using var service = new HistoricalRatesCleanupService(
            new ContextFactory(fixture),
            Options.Create(new HistoricalRatesCleanupOptions { RetentionDays = 90 }),
            clock,
            NullLogger<HistoricalRatesCleanupService>.Instance);

        await service.StartAsync(token);
        // Nothing is deleted before the scheduled time.
        Assert.Equal(2, (await StoredAsync()).Count);
        // The service starts waiting on its own thread, so the clock moves until a run has happened.
        for (var day = 0; day < 20 && (await StoredAsync()).Count == 2; day++)
        {
            clock.Advance(TimeSpan.FromDays(1));
            await Task.Delay(100, token);
        }
        await service.StopAsync(token);

        Assert.Equal(kept, Assert.Single(await StoredAsync()));

        async Task<List<DateTimeOffset>> StoredAsync()
        {
            await using var context = await fixture.CreateDbContextAsync();
            return await context.HistoricalFundingRates.Select(rate => rate.FundingTime).ToListAsync(token);
        }
    }

    private static HistoricalFundingRateDb Payment(DateTimeOffset fundingTime) => new()
    {
        Exchange = "Binance",
        NormalizedSymbol = "BTC-USDT",
        FundingRate = 0.0001m,
        FundingTime = fundingTime,
        CollectedOnUtc = fundingTime
    };

    private sealed class ContextFactory(HistoricalRatesPostgreSqlFixture fixture) : IDbContextFactory<HistoricalRatesDbContext>
    {
        public HistoricalRatesDbContext CreateDbContext() => fixture.CreateDbContextAsync().GetAwaiter().GetResult();
    }
}
