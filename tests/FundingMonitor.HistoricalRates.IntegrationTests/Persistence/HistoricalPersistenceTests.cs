using FundingMonitor.HistoricalRates.CollectHistoricalRates;
using FundingMonitor.HistoricalRates.Infrastructure.Persistence;
using FundingMonitor.HistoricalRates.IntegrationTests.Infrastructure;
using FundingMonitor.HistoricalRates.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FundingMonitor.HistoricalRates.IntegrationTests.Persistence;

[Collection("HistoricalRatesPostgreSql")]
public sealed class HistoricalPersistenceTests(HistoricalRatesPostgreSqlFixture fixture)
{
    [Fact]
    public async Task RepeatedFundingPoint_UpsertsOneRow()
    {
        await fixture.ResetAsync();
        var fundingPoint = TestHistory.BtcPoint;
        var market = new CountingExchangeMarketDataModule([fundingPoint]);
        await using var scope = await fixture.CreateScopeAsync(market);
        var collector = scope.ServiceProvider.GetRequiredService<HistoricalRatesCollector>();
        var cancellationToken = TestContext.Current.CancellationToken;
        await collector.CollectAsync(fundingPoint.Exchange, fundingPoint.Symbol, cancellationToken);
        await collector.CollectAsync(fundingPoint.Exchange, fundingPoint.Symbol, cancellationToken);

        Assert.Equal(2, market.HistoricalRequestCount);
        await using var verification = await fixture.CreateDbContextAsync();
        var point = Assert.Single(await verification.HistoricalFundingRates.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));
        Assert.Equal(TestHistory.BtcPoint.FundingRate, point.FundingRate);
    }

    [Fact]
    public async Task ConcurrentDeliveries_UpsertOneRow()
    {
        await fixture.ResetAsync();
        var fundingPoint = TestHistory.BtcPoint;
        await using var first = await fixture.CreateScopeAsync(new CountingExchangeMarketDataModule([fundingPoint]));
        await using var second = await fixture.CreateScopeAsync(new CountingExchangeMarketDataModule([fundingPoint]));
        var firstCollector = first.ServiceProvider.GetRequiredService<HistoricalRatesCollector>();
        var secondCollector = second.ServiceProvider.GetRequiredService<HistoricalRatesCollector>();
        var cancellationToken = TestContext.Current.CancellationToken;
        await Task.WhenAll(
            firstCollector.CollectAsync(fundingPoint.Exchange, fundingPoint.Symbol, cancellationToken),
            secondCollector.CollectAsync(fundingPoint.Exchange, fundingPoint.Symbol, cancellationToken));

        await using var verification = await fixture.CreateDbContextAsync();
        Assert.Single(await verification.HistoricalFundingRates.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task InvalidPointInBatch_RollsBackOtherPointUpdates()
    {
        await fixture.ResetAsync();
        await using var scope = await fixture.CreateScopeAsync(new CountingExchangeMarketDataModule([TestHistory.BtcPoint]));
        var repository = scope.ServiceProvider.GetRequiredService<IHistoricalRatesRepository>();
        var point = TestHistory.BtcPoint;
        var original = new HistoricalFundingRate(point.Exchange, point.Symbol, point.FundingRate, point.FundingTime, point.CollectedOnUtc);
        await repository.StoreHistoryAsync([original], TestContext.Current.CancellationToken);
        var exception = await Assert.ThrowsAsync<PostgresException>(() => repository.StoreHistoryAsync(
            [original with { FundingRate = 0.123m }, original with { FundingTime = point.FundingTime.AddHours(8), FundingRate = decimal.MaxValue }],
            TestContext.Current.CancellationToken));

        Assert.Equal(PostgresErrorCodes.NumericValueOutOfRange, exception.SqlState);
        await using var verification = await fixture.CreateDbContextAsync();
        var stored = Assert.Single(await verification.HistoricalFundingRates.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));
        Assert.Equal(point.FundingRate, stored.FundingRate);
    }

    [Fact]
    public async Task ChangedFundingPoint_UpdatesExistingRow()
    {
        await fixture.ResetAsync();
        await using var scope = await fixture.CreateScopeAsync(new CountingExchangeMarketDataModule([]));
        var store = scope.ServiceProvider.GetRequiredService<IHistoricalRatesRepository>();
        var point = TestHistory.BtcPoint;
        var original = new HistoricalFundingRate(point.Exchange, point.Symbol, point.FundingRate, point.FundingTime, point.CollectedOnUtc);
        await store.StoreHistoryAsync([original], TestContext.Current.CancellationToken);
        await store.StoreHistoryAsync([original with { FundingRate = 0.123m, CollectedOnUtc = point.CollectedOnUtc.AddMinutes(1) }], TestContext.Current.CancellationToken);
        await using var verification = await fixture.CreateDbContextAsync();
        var stored = Assert.Single(await verification.HistoricalFundingRates.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0.123m, stored.FundingRate);
        Assert.Equal(point.CollectedOnUtc.AddMinutes(1), stored.CollectedOnUtc);
    }

    [Fact]
    public async Task UnchangedFundingPoint_KeepsStoredRowUntouched()
    {
        await fixture.ResetAsync();
        await using var scope = await fixture.CreateScopeAsync(new CountingExchangeMarketDataModule([]));
        var store = scope.ServiceProvider.GetRequiredService<IHistoricalRatesRepository>();
        var point = TestHistory.BtcPoint;
        var original = new HistoricalFundingRate(point.Exchange, point.Symbol, point.FundingRate, point.FundingTime, point.CollectedOnUtc);
        await store.StoreHistoryAsync([original], TestContext.Current.CancellationToken);
        await store.StoreHistoryAsync([original with { CollectedOnUtc = point.CollectedOnUtc.AddMinutes(1) }], TestContext.Current.CancellationToken);

        await using var verification = await fixture.CreateDbContextAsync();
        var stored = Assert.Single(await verification.HistoricalFundingRates.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));
        Assert.Equal(point.CollectedOnUtc, stored.CollectedOnUtc);
    }
}
