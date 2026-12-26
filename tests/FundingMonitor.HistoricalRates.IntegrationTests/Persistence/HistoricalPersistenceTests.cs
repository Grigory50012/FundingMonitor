using FundingMonitor.HistoricalRates.CollectHistoricalRates;
using FundingMonitor.HistoricalRates.GetFundingPayments;
using FundingMonitor.HistoricalRates.Persistence;
using FundingMonitor.HistoricalRates.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using FundingMonitor.SharedKernel;
using Npgsql;
using Xunit;

namespace FundingMonitor.HistoricalRates.IntegrationTests.Persistence;

[Collection("HistoricalRatesPostgreSql")]
public sealed class HistoricalPersistenceTests(HistoricalRatesPostgreSqlFixture fixture) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await fixture.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task RepeatedFundingPoint_UpsertsOneRow()
    {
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
    public async Task LatestPayments_ReturnTheNewestPaymentOfEachContract()
    {
        await using var scope = await fixture.CreateScopeAsync(new CountingExchangeMarketDataModule([]));
        var repository = scope.ServiceProvider.GetRequiredService<IHistoricalRatesRepository>();
        var cancellationToken = TestContext.Current.CancellationToken;
        var time = new DateTimeOffset(2026, 12, 8, 8, 0, 0, TimeSpan.Zero);
        HistoricalFundingRate Rate(string exchange, string symbol, DateTimeOffset fundingTime) =>
            new(ExchangeId.Parse(exchange), Symbol.Create(symbol), 0.0001m, fundingTime, fundingTime);
        await repository.StoreHistoryAsync(
        [
            Rate("Binance", "BTC-USDT", time.AddHours(-8)),
            Rate("Binance", "BTC-USDT", time),
            Rate("Binance", "ETH-USDT", time.AddHours(-8)),
            Rate("OKX", "BTC-USDT", time.AddHours(-4))
        ], cancellationToken);

        var latest = await repository.GetLatestPaymentsAsync(cancellationToken);

        Assert.Equal(
            new[]
            {
                new LatestPayment(ExchangeId.Parse("Binance"), Symbol.Create("BTC-USDT"), time),
                new LatestPayment(ExchangeId.Parse("Binance"), Symbol.Create("ETH-USDT"), time.AddHours(-8)),
                new LatestPayment(ExchangeId.Parse("OKX"), Symbol.Create("BTC-USDT"), time.AddHours(-4))
            },
            latest.OrderBy(item => item.Exchange.Value).ThenBy(item => item.Symbol.Value));
    }

    [Fact]
    public async Task ConcurrentCollections_UpsertOneRow()
    {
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
    public async Task SpecialFlagOfStoredPoint_IsUpdatedAndRead()
    {
        await using var scope = await fixture.CreateScopeAsync(new CountingExchangeMarketDataModule([]));
        var store = scope.ServiceProvider.GetRequiredService<IHistoricalRatesRepository>();
        var point = TestHistory.BtcPoint;
        // Rows stored before the flag existed are regular; the next collection marks the special one.
        var original = new HistoricalFundingRate(point.Exchange, point.Symbol, point.FundingRate, point.FundingTime, point.CollectedOnUtc);
        await store.StoreHistoryAsync([original], TestContext.Current.CancellationToken);
        await store.StoreHistoryAsync([original with { IsSpecial = true }], TestContext.Current.CancellationToken);

        var stored = Assert.Single(await store.GetPaymentsAsync(new PaymentsQuery(null), TestContext.Current.CancellationToken));
        Assert.True(stored.IsSpecial);
    }

    [Fact]
    public async Task UnchangedFundingPoint_KeepsStoredRowUntouched()
    {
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

    [Fact]
    public async Task Version_GrowsOnlyWhenStoredPaymentsChange()
    {
        await using var scope = await fixture.CreateScopeAsync(new CountingExchangeMarketDataModule([]));
        var store = scope.ServiceProvider.GetRequiredService<IHistoricalRatesRepository>();
        var version = scope.ServiceProvider.GetRequiredService<HistoryVersion>();
        var token = TestContext.Current.CancellationToken;
        var point = TestHistory.BtcPoint;
        var original = new HistoricalFundingRate(point.Exchange, point.Symbol, point.FundingRate, point.FundingTime, point.CollectedOnUtc);

        await store.StoreHistoryAsync([original], token);
        var inserted = version.Current;
        await store.StoreHistoryAsync([original with { CollectedOnUtc = point.CollectedOnUtc.AddMinutes(1) }], token);
        Assert.Equal(inserted, version.Current);
        await store.StoreHistoryAsync([original with { FundingRate = 0.123m }], token);
        Assert.True(version.Current > inserted);

        // The answer may be lost after the rows were committed.
        var changed = version.Current;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            store.StoreHistoryAsync([original], new CancellationToken(canceled: true)));
        Assert.True(version.Current > changed);
    }

    [Fact]
    public async Task Payments_AreReadInClosedWindowAcrossContracts()
    {
        var since = new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);
        var until = since.AddDays(1);
        await using (var seed = await fixture.CreateDbContextAsync())
        {
            seed.HistoricalFundingRates.AddRange(
                Row("Binance", "BTC-USDT", since.AddTicks(-10), 0.1m),
                Row("Binance", "BTC-USDT", since, 0.15m), // At the window start: included.
                Row("Binance", "BTC-USDT", since.AddHours(8), 0.2m),
                Row("OKX", "ETH-USDT", since.AddHours(12), 0.3m),
                Row("Bybit", "1000PEPE-USDT", until, 0.4m), // At the window end: included.
                Row("Binance", "BTC-USDT", until.AddTicks(10), 0.5m));
            await seed.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var scope = await fixture.CreateScopeAsync(new CountingExchangeMarketDataModule([]));
        var reader = new HistoricalRatesReader(scope.ServiceProvider.GetRequiredService<IHistoricalRatesRepository>(), new HistoryVersion());
        var payments = await reader.GetPaymentsAsync(since, until, TestContext.Current.CancellationToken);

        Assert.Equal(
            [("Binance", "BTC-USDT", 0.15m), ("Binance", "BTC-USDT", 0.2m), ("OKX", "ETH-USDT", 0.3m), ("Bybit", "1000PEPE-USDT", 0.4m)],
            payments.OrderBy(payment => payment.FundingTime)
                .Select(payment => (payment.Exchange.Value, payment.Symbol.Value, payment.FundingRate)));
        Assert.Equal(ExchangeId.Parse("Bybit"), payments.Single(payment => payment.FundingTime == until).Exchange);
    }

    private static HistoricalFundingRateDb Row(string exchange, string symbol, DateTimeOffset fundingTime, decimal rate) => new()
    {
        Exchange = exchange,
        NormalizedSymbol = symbol,
        FundingRate = rate,
        FundingTime = fundingTime,
        CollectedOnUtc = fundingTime
    };
}
