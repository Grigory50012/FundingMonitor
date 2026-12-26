using FundingMonitor.Arbitrage.GetFundingArbitrage;
using FundingMonitor.Arbitrage.UnitTests.TestData;
using FundingMonitor.HistoricalRates.Contracts;
using FundingMonitor.SharedKernel;
using Xunit;

namespace FundingMonitor.Arbitrage.UnitTests.FundingHistory;

public sealed class FundingHistoryCacheTests
{
    [Fact]
    public async Task Reload_AddsStatisticsToTheTable()
    {
        var now = DateTimeOffset.UtcNow;
        var current = new StubCurrentMarketDataModule([
            Quotes.Create("Binance", "BTC-USDT", 100m, 0.0002m, 21.9m, now),
            Quotes.Create("Bybit", "BTC-USDT", 100m, 0.0001m, 10.95m, now)
        ]);
        var history = ArbitrageServices.History(new StubHistoricalRatesModule(
            [.. Payments.Create("Binance", "BTC-USDT", now, 0.0002m), .. Payments.Create("Bybit", "BTC-USDT", now, 0.0001m)]));
        var handler = ArbitrageServices.FundingHandler(current, history);
        var token = TestContext.Current.CancellationToken;

        // Before the first load the table works without statistics.
        Assert.Null(Assert.Single(await handler.HandleAsync(new GetFundingArbitrageQuery(null, null), token)).SpreadApr7d);

        await history.ReloadAsync(token);

        Assert.NotNull(Assert.Single(await handler.HandleAsync(new GetFundingArbitrageQuery(null, null), token)).SpreadApr7d);
    }

    [Fact]
    public async Task Reload_LeavesSpecialRatesOutOfStatistics()
    {
        var now = DateTimeOffset.UtcNow;
        var current = new StubCurrentMarketDataModule([
            Quotes.Create("Binance", "BTC-USDT", 100m, 0.0002m, 21.9m, now),
            Quotes.Create("Bybit", "BTC-USDT", 100m, 0.0001m, 10.95m, now)
        ]);
        // A dividend charged to the short leg one second after a regular payment (EWY, 15.12: −11.567%).
        var dividend = new FundingPaymentView(
            ExchangeId.Parse("Binance"), Symbol.Create("BTC-USDT"), now.AddHours(-8).AddSeconds(1), -0.11567m, IsSpecial: true);
        var withDividend = ArbitrageServices.History(new StubHistoricalRatesModule(
            [.. Payments.Create("Binance", "BTC-USDT", now, 0.0002m), dividend, .. Payments.Create("Bybit", "BTC-USDT", now, 0.0001m)]));
        var regularOnly = ArbitrageServices.History(new StubHistoricalRatesModule(
            [.. Payments.Create("Binance", "BTC-USDT", now, 0.0002m), .. Payments.Create("Bybit", "BTC-USDT", now, 0.0001m)]));
        var token = TestContext.Current.CancellationToken;
        await withDividend.ReloadAsync(token);
        await regularOnly.ReloadAsync(token);

        var query = new GetFundingArbitrageQuery(null, null);
        var pair = Assert.Single(await ArbitrageServices.FundingHandler(current, withDividend).HandleAsync(query, token));
        var expected = Assert.Single(await ArbitrageServices.FundingHandler(current, regularOnly).HandleAsync(query, token));
        Assert.True(pair.SpreadApr1d > 0m);
        Assert.Equal(
            (expected.SpreadApr1d, expected.SpreadApr3d, expected.SpreadApr7d, expected.PositiveShare7d, expected.PositiveStreakDays),
            (pair.SpreadApr1d, pair.SpreadApr3d, pair.SpreadApr7d, pair.PositiveShare7d, pair.PositiveStreakDays));
    }

    [Fact]
    public async Task Reload_ReadsPaymentsOnlyWhenTheyHaveChanged()
    {
        var module = new StubHistoricalRatesModule([.. Payments.Create("Binance", "BTC-USDT", DateTimeOffset.UtcNow, 0.0002m)]);
        var history = ArbitrageServices.History(module);
        var token = TestContext.Current.CancellationToken;
        await history.ReloadAsync(token);
        var loaded = history.Current;

        await history.ReloadAsync(token);
        Assert.Equal(1, module.Reads);
        Assert.Same(loaded, history.Current);

        module.Version++;
        await history.ReloadAsync(token);
        Assert.Equal(2, module.Reads);
        Assert.NotSame(loaded, history.Current);
    }

    [Fact]
    public async Task FailedReload_KeepsThePreviousHistory()
    {
        var now = DateTimeOffset.UtcNow;
        var module = new StubHistoricalRatesModule(
            [.. Payments.Create("Binance", "BTC-USDT", now, 0.0002m), .. Payments.Create("Bybit", "BTC-USDT", now, 0.0001m)]);
        var history = ArbitrageServices.History(module);
        var token = TestContext.Current.CancellationToken;
        await history.ReloadAsync(token);
        var loaded = history.Current;

        module.Fail = true;
        module.Version++;
        await history.ReloadAsync(token);

        // The same instance: the snapshot is not rebuilt and the statistics stay in the table.
        Assert.Same(loaded, history.Current);
        Assert.NotEmpty(loaded.Payments);

        // The missed change is loaded by the next check even if nothing has changed since.
        module.Fail = false;
        await history.ReloadAsync(token);
        Assert.NotSame(loaded, history.Current);
    }
}
