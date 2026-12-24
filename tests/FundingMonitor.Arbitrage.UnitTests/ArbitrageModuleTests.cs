using FundingMonitor.Arbitrage.GetArbitrageCoins;
using FundingMonitor.Arbitrage.GetFundingArbitrage;
using FundingMonitor.Arbitrage.FundingHistory;
using FundingMonitor.Arbitrage.GetFuturesArbitrage;
using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.HistoricalRates.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FundingMonitor.Arbitrage.UnitTests;

public sealed class ArbitrageModuleTests
{
    [Fact]
    public async Task SeparateRequests_ShareSnapshotUntilQuotesChange()
    {
        var binance = TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m);
        var current = new StubCurrentMarketDataModule([
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m),
            binance
        ]);
        var services = new ServiceCollection();
        services.AddSingleton<ICurrentMarketDataModule>(current);
        services.AddArbitrageModule(new ConfigurationManager());
        using var provider = services.BuildServiceProvider();
        using var firstScope = provider.CreateScope();
        using var secondScope = provider.CreateScope();
        var token = TestContext.Current.CancellationToken;

        var first = await firstScope.ServiceProvider.GetRequiredService<ArbitrageQuotes>().GetSnapshotAsync(token);
        var second = await secondScope.ServiceProvider.GetRequiredService<ArbitrageQuotes>().GetSnapshotAsync(token);

        Assert.Same(first, second);
        var pair = Assert.Single(first.Pairs);
        Assert.Equal(ExchangeId.Parse("Binance"), pair.A.Exchange);
        Assert.Equal(ExchangeId.Parse("Bybit"), pair.B.Exchange);

        // A new poll of one exchange moves its observation time: the snapshot is rebuilt with the new quote.
        current.Rates = [current.Rates[0], binance with { BidPrice = 101m, AskPrice = 101m, LastSeenOnUtc = binance.LastSeenOnUtc.AddSeconds(5) }];
        var third = await firstScope.ServiceProvider.GetRequiredService<ArbitrageQuotes>().GetSnapshotAsync(token);
        Assert.NotSame(first, third);
        Assert.Equal(101m, Assert.Single(third.Pairs).A.BidPrice);

        // A quote going stale changes the count even when no exchange answered.
        current.Rates = [current.Rates[1]];
        Assert.Empty((await firstScope.ServiceProvider.GetRequiredService<ArbitrageQuotes>().GetSnapshotAsync(token)).Pairs);
    }

    [Fact]
    public async Task HistoryReload_RebuildsSnapshotWithStatistics()
    {
        var now = DateTimeOffset.UtcNow;
        var current = new StubCurrentMarketDataModule([
            TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0.0002m, 21.9m, now),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 100m, 0.0001m, 10.95m, now)
        ]);
        var history = History(new StubHistoricalRatesModule(
            [.. Payments("Binance", "BTC-USDT", now, 0.0002m), .. Payments("Bybit", "BTC-USDT", now, 0.0001m)]));
        var handler = CreateHandler(current, new FundingArbitrageOptions(), history);
        var token = TestContext.Current.CancellationToken;

        // Before the first load the table works without statistics.
        Assert.Null(Assert.Single(await handler.HandleAsync(new GetFundingArbitrageQuery(null, null), token)).SpreadApr7d);

        await history.ReloadAsync(token);

        Assert.NotNull(Assert.Single(await handler.HandleAsync(new GetFundingArbitrageQuery(null, null), token)).SpreadApr7d);
    }

    [Fact]
    public async Task HistoryReload_LeavesSpecialRatesOutOfStatistics()
    {
        var now = DateTimeOffset.UtcNow;
        var current = new StubCurrentMarketDataModule([
            TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0.0002m, 21.9m, now),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 100m, 0.0001m, 10.95m, now)
        ]);
        // A dividend charged to the short leg one second after a regular payment (EWY, 15.12: −11.567%).
        var dividend = new FundingPaymentView(
            ExchangeId.Parse("Binance"), Symbol.Create("BTC-USDT"), now.AddHours(-8).AddSeconds(1), -0.11567m, IsSpecial: true);
        var withDividend = History(new StubHistoricalRatesModule(
            [.. Payments("Binance", "BTC-USDT", now, 0.0002m), dividend, .. Payments("Bybit", "BTC-USDT", now, 0.0001m)]));
        var regularOnly = History(new StubHistoricalRatesModule(
            [.. Payments("Binance", "BTC-USDT", now, 0.0002m), .. Payments("Bybit", "BTC-USDT", now, 0.0001m)]));
        var token = TestContext.Current.CancellationToken;
        await withDividend.ReloadAsync(token);
        await regularOnly.ReloadAsync(token);

        var query = new GetFundingArbitrageQuery(null, null);
        var pair = Assert.Single(await CreateHandler(current, new FundingArbitrageOptions(), withDividend).HandleAsync(query, token));
        var expected = Assert.Single(await CreateHandler(current, new FundingArbitrageOptions(), regularOnly).HandleAsync(query, token));
        Assert.True(pair.SpreadApr1d > 0m);
        Assert.Equal(
            (expected.SpreadApr1d, expected.SpreadApr3d, expected.SpreadApr7d, expected.PositiveShare7d, expected.PositiveStreakDays),
            (pair.SpreadApr1d, pair.SpreadApr3d, pair.SpreadApr7d, pair.PositiveShare7d, pair.PositiveStreakDays));
    }

    [Fact]
    public async Task FailedHistoryReload_KeepsThePreviousHistory()
    {
        var now = DateTimeOffset.UtcNow;
        var module = new StubHistoricalRatesModule(
            [.. Payments("Binance", "BTC-USDT", now, 0.0002m), .. Payments("Bybit", "BTC-USDT", now, 0.0001m)]);
        var history = History(module);
        var token = TestContext.Current.CancellationToken;
        await history.ReloadAsync(token);
        var loaded = history.Current;

        module.Fail = true;
        await history.ReloadAsync(token);

        // The same instance: the snapshot is not rebuilt and the statistics stay in the table.
        Assert.Same(loaded, history.Current);
        Assert.NotEmpty(loaded.Payments);
    }

    [Fact]
    public async Task ConcurrentRequests_ShareOneRebuild()
    {
        var current = new StubCurrentMarketDataModule([
            TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m)
        ]);
        var quotes = Quotes(current);
        var token = TestContext.Current.CancellationToken;

        var snapshots = await Task.WhenAll(Enumerable.Range(0, 16)
            .Select(_ => Task.Run(() => quotes.GetSnapshotAsync(token), token)));

        Assert.All(snapshots, snapshot => Assert.Same(snapshots[0], snapshot));
    }

    [Fact]
    public async Task HandleAsync_ExcludesOnlyIncompleteLegsAndExpiresAfterPaymentGrace()
    {
        var time = new MutableTimeProvider { Now = DateTimeOffset.UtcNow };
        var payment = time.Now.AddSeconds(10);
        var current = new StubCurrentMarketDataModule([
            TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0m, 0m, time.Now)
                with { NextFundingTime = payment },
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m, time.Now),
            TestCurrentRate.Create("OKX", "BTC-USDT", 101m, 0.001m, 109.5m, time.Now)
                with { AskPrice = null }
        ]);
        var handler = new GetFundingArbitrageHandler(Quotes(current, time: time), time);
        var token = TestContext.Current.CancellationToken;

        var pair = Assert.Single(await handler.HandleAsync(new GetFundingArbitrageQuery(null, null), token));
        Assert.Equal("Binance", pair.ShortExchange);
        Assert.Equal("Bybit", pair.LongExchange);

        // The quotes have not changed, so the snapshot is the same: the payment is checked on every request.
        // Exchanges report the passed payment for a few seconds, so the pair stays for the grace period.
        time.Now = payment;
        Assert.Single(await handler.HandleAsync(new GetFundingArbitrageQuery(null, null), token));
        time.Now = payment + FundingArbitrageOpportunity.SettlementGrace;
        Assert.Empty(await handler.HandleAsync(new GetFundingArbitrageQuery(null, null), token));
    }

    [Fact]
    public async Task HandleAsync_JustPaidLeg_ShowsItsFollowingPayment()
    {
        // Bybit INIT 24.12: 8 s after the 19:00 payment the exchange still reported 19:00 as the next one.
        var time = new MutableTimeProvider { Now = DateTimeOffset.UtcNow };
        var paid = time.Now.AddSeconds(-8);
        var current = new StubCurrentMarketDataModule([
            TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m, time.Now),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, -0.001m, -876m, time.Now, intervalHours: 1)
                with { NextFundingTime = paid }
        ]);
        var handler = new GetFundingArbitrageHandler(Quotes(current, time: time), time);

        var pair = Assert.Single(await handler.HandleAsync(new GetFundingArbitrageQuery(null, null), TestContext.Current.CancellationToken));
        Assert.Equal("Bybit", pair.ExchangeB);
        Assert.Equal(paid.AddHours(1), pair.NextFundingTimeB);
    }

    private sealed class MutableTimeProvider : TimeProvider
    {
        public DateTimeOffset Now { get; set; }
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void AddArbitrageModule_ResolvesGetFundingArbitrageHandler()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ICurrentMarketDataModule>(new StubCurrentMarketDataModule([]));
        services.AddArbitrageModule(new ConfigurationManager());

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var handler = scope.ServiceProvider.GetRequiredService<GetFundingArbitrageHandler>();

        Assert.NotNull(handler);
    }

    [Fact]
    public async Task HandleAsync_TwoFreshExchanges_ReturnsCalculatedOpportunity()
    {
        var current = new StubCurrentMarketDataModule(
        [
            TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m)
        ]);
        var handler = CreateHandler(current, new FundingArbitrageOptions());

        var result = await handler.HandleAsync(
            new GetFundingArbitrageQuery("BTC", null), TestContext.Current.CancellationToken);

        var opportunity = Assert.Single(result);
        Assert.Equal(109.5m, opportunity.AprA);
        Assert.Equal(-109.5m, opportunity.AprB);
        Assert.Equal(219m, opportunity.AprSpread);
        Assert.Equal("Binance", opportunity.ShortExchange);
        Assert.Equal("Bybit", opportunity.LongExchange);
        Assert.Equal(1m, opportunity.PriceSpread);
    }

    [Fact]
    public async Task HandleAsync_ReturnsWhenEachLegWasLastSeen()
    {
        var binanceSeen = DateTimeOffset.UtcNow.AddSeconds(-2);
        var bybitSeen = DateTimeOffset.UtcNow.AddSeconds(-90);
        var current = new StubCurrentMarketDataModule(
        [
            TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m, binanceSeen),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m, bybitSeen)
        ]);
        var handler = CreateHandler(current, new FundingArbitrageOptions());

        var opportunity = Assert.Single(await handler.HandleAsync(
            new GetFundingArbitrageQuery(null, null), TestContext.Current.CancellationToken));

        Assert.Equal(binanceSeen, opportunity.LastSeenOnUtcA);
        Assert.Equal(bybitSeen, opportunity.LastSeenOnUtcB);
    }

    [Fact]
    public async Task HandleAsync_ReturnsLiquidityAndRateLimitsOfEachLeg()
    {
        var current = new StubCurrentMarketDataModule(
        [
            TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m) with
                { Volume24hUsd = 5_000_000m, OpenInterestUsd = 2_000_000m, FundingRateCap = 0.02m, FundingRateFloor = -0.015m },
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m) with { Volume24hUsd = 300_000m }
        ]);
        var handler = CreateHandler(current, new FundingArbitrageOptions());

        var opportunity = Assert.Single(await handler.HandleAsync(
            new GetFundingArbitrageQuery(null, null), TestContext.Current.CancellationToken));

        Assert.Equal(5_000_000m, opportunity.Volume24hUsdA);
        Assert.Equal(300_000m, opportunity.Volume24hUsdB);
        Assert.Equal(2_000_000m, opportunity.OpenInterestUsdA);
        Assert.Null(opportunity.OpenInterestUsdB);
        Assert.Equal(0.02m, opportunity.FundingRateCapA);
        Assert.Equal(-0.015m, opportunity.FundingRateFloorA);
        Assert.Null(opportunity.FundingRateCapB);
    }

    [Fact]
    public async Task HandleAsync_ReturnsAnnouncedDelistingOfEachLegOnBothTabs()
    {
        var delisting = new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);
        var current = new StubCurrentMarketDataModule(
        [
            TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m) with { DelistingOnUtc = delisting },
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m)
        ]);
        var token = TestContext.Current.CancellationToken;

        var funding = Assert.Single(await CreateHandler(current, new FundingArbitrageOptions())
            .HandleAsync(new GetFundingArbitrageQuery(null, null), token));
        var futures = Assert.Single(await new GetFuturesArbitrageHandler(Quotes(current))
            .HandleAsync(new GetFuturesArbitrageQuery(null, null, null, null), token));

        Assert.Equal(delisting, funding.DelistingOnUtcA);
        Assert.Null(funding.DelistingOnUtcB);
        Assert.Equal(delisting, futures.DelistingOnUtcA);
        Assert.Null(futures.DelistingOnUtcB);
    }

    [Fact]
    public async Task HandleAsync_AssetType_IsReturnedAndFiltersBothTabs()
    {
        var current = new StubCurrentMarketDataModule(
        [
            TestCurrentRate.Create("Bybit", "AAPL-USDT", 100m, 0.001m, 109.5m) with { AssetType = AssetType.Stock },
            TestCurrentRate.Create("OKX", "AAPL-USDT", 99m, -0.001m, -109.5m) with { AssetType = AssetType.Stock },
            TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m)
        ]);
        var token = TestContext.Current.CancellationToken;
        var funding = CreateHandler(current, new FundingArbitrageOptions());
        var futures = new GetFuturesArbitrageHandler(Quotes(current));

        var all = await funding.HandleAsync(new GetFundingArbitrageQuery(null, null), token);
        Assert.Equal("stock", Assert.Single(all, pair => pair.Symbol == "AAPL-USDT").AssetType);
        Assert.Equal("crypto", Assert.Single(all, pair => pair.Symbol == "BTC-USDT").AssetType);

        var stocks = await funding.HandleAsync(new GetFundingArbitrageQuery(null, null, AssetType: AssetType.Stock), token);
        Assert.Equal("AAPL-USDT", Assert.Single(stocks).Symbol);
        var cryptoFutures = await futures.HandleAsync(
            new GetFuturesArbitrageQuery(null, null, null, null, AssetType: AssetType.Crypto), token);
        Assert.Equal("BTC-USDT", Assert.Single(cryptoFutures).Symbol);
    }

    [Theory]
    [InlineData(AssetType.Crypto, AssetType.Stock, AssetType.Stock)]
    [InlineData(AssetType.Stock, AssetType.Other, AssetType.Other)]
    [InlineData(AssetType.Commodity, AssetType.Crypto, AssetType.Commodity)]
    [InlineData(AssetType.Stock, AssetType.Stock, AssetType.Stock)]
    public void Combine_MoreSpecificLabelWinsWhicheverLegItIs(AssetType a, AssetType b, AssetType expected)
    {
        Assert.Equal(expected, AssetTypes.Combine(a, b));
        Assert.Equal(expected, AssetTypes.Combine(b, a));
    }

    [Fact]
    public async Task HandleAsync_MinVolume_KeepsPairsWhereBothLegsTradeEnough()
    {
        var current = new StubCurrentMarketDataModule(
        [
            TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m) with { Volume24hUsd = 5_000_000m },
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m) with { Volume24hUsd = 1_000_000m },
            TestCurrentRate.Create("OKX", "BTC-USDT", 99m, -0.001m, -109.5m)
        ]);
        var handler = CreateHandler(current, new FundingArbitrageOptions());
        var token = TestContext.Current.CancellationToken;

        var pair = Assert.Single(await handler.HandleAsync(
            new GetFundingArbitrageQuery(null, null, MinVolume24hUsd: 1_000_000m), token));
        Assert.Equal(["Binance", "Bybit"], new[] { pair.ExchangeA, pair.ExchangeB });
        // The weaker leg decides; OKX with unknown volume never passes the filter.
        Assert.Empty(await handler.HandleAsync(new GetFundingArbitrageQuery(null, null, MinVolume24hUsd: 1_000_001m), token));
        // Bybit–OKX have equal rates and are hidden anyway.
        Assert.Equal(2, (await handler.HandleAsync(new GetFundingArbitrageQuery(null, null), token)).Count);
    }

    [Fact]
    public async Task HandleAsync_PairWithZeroAprSpread_IsHidden()
    {
        var current = new StubCurrentMarketDataModule(
        [
            TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0m, 0m),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, 0m, 0m),
            TestCurrentRate.Create("OKX", "BTC-USDT", 99m, 0.0001m, 10.95m)
        ]);
        var handler = CreateHandler(current, new FundingArbitrageOptions());

        var result = await handler.HandleAsync(new GetFundingArbitrageQuery(null, null), TestContext.Current.CancellationToken);

        // Binance–Bybit earns nothing; both pairs with OKX stay.
        Assert.Equal(2, result.Count);
        Assert.All(result, opportunity => Assert.Contains("OKX", new[] { opportunity.ExchangeA, opportunity.ExchangeB }));
    }

    [Fact]
    public async Task HandleAsync_ResultCannotBeMutated()
    {
        var current = new StubCurrentMarketDataModule(
        [
            TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m)
        ]);
        var handler = CreateHandler(current, new FundingArbitrageOptions());

        var result = await handler.HandleAsync(
            new GetFundingArbitrageQuery(null, null), TestContext.Current.CancellationToken);

        var list = Assert.IsAssignableFrom<IList<FundingArbitrageDto>>(result);
        Assert.Throws<NotSupportedException>(() => list[0] = list[0]);
    }

    [Fact]
    public async Task HandleAsync_AppliesAllFiltersAndInclusiveBoundaries()
    {
        var current = new StubCurrentMarketDataModule(
        [
            TestCurrentRate.Create("Binance", "BTC-USDT", 99m, 0.00002m, 3m),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 101m, 0.00001m, 1m),
            TestCurrentRate.Create("OKX", "BTC-USDT", 101m, 0.00001m, 1m, intervalHours: 4),
            TestCurrentRate.Create("Binance", "ETH-USDT", 99m, 0.00002m, 3m),
            TestCurrentRate.Create("Bybit", "ETH-USDT", 101m, 0.00001m, 1m)
        ]);
        var handler = CreateHandler(current, new FundingArbitrageOptions());
        var query = new GetFundingArbitrageQuery("btc", [ExchangeId.Parse("Binance"), ExchangeId.Parse("Bybit")],
            MinAprPercent: 2m, MaxAdversePriceSpreadPercent: 2m, SameFundingIntervalOnly: true);
        var token = TestContext.Current.CancellationToken;

        Assert.Equal(-2m, Assert.Single(await handler.HandleAsync(query, token)).PriceSpreadPercent);
        Assert.Empty(await handler.HandleAsync(query with { MinAprPercent = 2.1m }, token));
        Assert.Empty(await handler.HandleAsync(query with { MaxAdversePriceSpreadPercent = 1.9m }, token));
        var mixed = query with { Exchanges = [ExchangeId.Parse("Binance"), ExchangeId.Parse("OKX")] };
        Assert.Empty(await handler.HandleAsync(mixed, token));
        Assert.Single(await handler.HandleAsync(mixed with { SameFundingIntervalOnly = false }, token));
        // Bybit–OKX (APR 1 and 1) earns nothing and is hidden: 3 of the 4 pairs remain.
        Assert.Equal(3, (await handler.HandleAsync(new GetFundingArbitrageQuery(null, null), token)).Count);
    }

    [Fact]
    public async Task HandleAsync_ZeroPriceLimitKeepsFavorableSpreads()
    {
        var current = new StubCurrentMarketDataModule(
        [
            TestCurrentRate.Create("Binance", "BTC-USDT", 99m, 0.00001m, 1m),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 101m, 0.00002m, 3m),
            TestCurrentRate.Create("OKX", "BTC-USDT", 0m, 0.00003m, 4m)
        ]);
        var handler = CreateHandler(current, new FundingArbitrageOptions());
        var query = new GetFundingArbitrageQuery(null, null, MaxAdversePriceSpreadPercent: 0m);

        var match = Assert.Single(await handler.HandleAsync(query, TestContext.Current.CancellationToken));
        Assert.Equal(2m, match.PriceSpreadPercent);
    }

    [Fact]
    public async Task HandleAsync_UnknownIntervalIsExcluded()
    {
        var current = new StubCurrentMarketDataModule(
        [
            TestCurrentRate.Create("Binance", "BTC-USDT", 101m, 0.00002m, 3m),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, 0.00001m, 0m, intervalHours: null)
        ]);
        var handler = CreateHandler(current, new FundingArbitrageOptions());
        var token = TestContext.Current.CancellationToken;
        var query = new GetFundingArbitrageQuery(null, null);

        Assert.Empty(await handler.HandleAsync(query, token));
        Assert.Empty(await handler.HandleAsync(query with { MinAprPercent = 0m }, token));
        Assert.Empty(await handler.HandleAsync(query with { MaxAdversePriceSpreadPercent = 0m }, token));
        Assert.Empty(await handler.HandleAsync(query with { SameFundingIntervalOnly = true }, token));
    }

    [Fact]
    public async Task FuturesSelectsPriceDirectionAndAppliesInclusiveFilters()
    {
        var current = new StubCurrentMarketDataModule(
        [
            TestCurrentRate.Create("Binance", "BTC-USDT", 99m, 0.00002m, 10m),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 101m, 0.00001m, 2m),
            TestCurrentRate.Create("OKX", "BTC-USDT", 100m, 0.00001m, 2m)
                with { BidPrice = 99m, AskPrice = 101m }
        ]);
        var handler = new GetFuturesArbitrageHandler(
            Quotes(current));
        var query = new GetFuturesArbitrageQuery("btc", null, 2m, 8m);
        var token = TestContext.Current.CancellationToken;

        var pair = Assert.Single(await handler.HandleAsync(query, token));
        Assert.Equal("Bybit", pair.ShortExchange);
        Assert.Equal("Binance", pair.LongExchange);
        Assert.Equal(2m, pair.PriceSpreadPercent);
        Assert.Equal(-8m, pair.AprSpread);
        Assert.Empty(await handler.HandleAsync(query with { MinPriceSpreadPercent = 2.01m }, token));
        Assert.Empty(await handler.HandleAsync(query with { MaxAdverseAprPercent = 7.99m }, token));
        Assert.Empty(await handler.HandleAsync(query with { Exchanges = [ExchangeId.Parse("Bybit")] }, token));
        Assert.Empty(await handler.HandleAsync(query with { MinVolume24hUsd = 1m }, token));
    }

    [Fact]
    public async Task FuturesWithUnknownAprIsAvailableOnlyWithoutAprLimit()
    {
        var current = new StubCurrentMarketDataModule(
        [
            TestCurrentRate.Create("Binance", "BTC-USDT", 99m, 0m, 0m)
                with { FundingRate = null },
            TestCurrentRate.Create("Bybit", "BTC-USDT", 101m, 0m, 0m)
                with { NextFundingTime = null }
        ]);
        var handler = new GetFuturesArbitrageHandler(
            Quotes(current));
        var query = new GetFuturesArbitrageQuery(null, null, null, null);
        var token = TestContext.Current.CancellationToken;

        Assert.Null(Assert.Single(await handler.HandleAsync(query, token)).AprSpread);
        Assert.Empty(await handler.HandleAsync(query with { MaxAdverseAprPercent = 100m }, token));
    }

    [Fact]
    public async Task HandleAsync_PairsCoinListedPerThousandWithSingleCoin()
    {
        var now = DateTimeOffset.UtcNow;
        var current = new StubCurrentMarketDataModule(
        [
            TestCurrentRate.Create("Binance", "1000PEPE-USDT", 0.0101m, 0.0002m, 21.9m, now),
            TestCurrentRate.Create("OKX", "PEPE-USDT", 0.00001m, 0.0001m, 10.95m, now)
        ]);
        var history = new StubHistoricalRatesModule(
        [
            .. Payments("Binance", "1000PEPE-USDT", now, 0.0002m),
            .. Payments("OKX", "PEPE-USDT", now, 0.0001m),
            // The coin's own symbol on Binance is another asset: its history must not be used.
            .. Payments("Binance", "PEPE-USDT", now, -0.01m)
        ]);
        var cache = History(history);
        var token = TestContext.Current.CancellationToken;
        await cache.ReloadAsync(token);
        var handler = CreateHandler(current, new FundingArbitrageOptions(), cache);

        var pair = Assert.Single(await handler.HandleAsync(new GetFundingArbitrageQuery(null, null), token));

        Assert.Equal("PEPE-USDT", pair.Symbol);
        Assert.Equal(("1000PEPE-USDT", "PEPE-USDT"), (pair.SymbolA, pair.SymbolB));
        Assert.Equal((1000, 1), (pair.MultiplierA, pair.MultiplierB));
        // Prices stay as on the exchange; the spread compares one coin: 0.0000101 against 0.00001.
        Assert.Equal(0.0101m, pair.BidPriceA);
        Assert.Equal(0.0000001m, pair.PriceSpread);
        Assert.Equal(100m * 0.0000001m / 0.00001005m, pair.PriceSpreadPercent);
        Assert.Equal("https://www.binance.com/en/futures/1000PEPEUSDT", pair.ExchangeAUrl);
        Assert.Equal("https://www.okx.com/en/trade-swap/pepe-usdt-swap", pair.ExchangeBUrl);
        // History is looked up by each leg's own symbol: 0.02% − 0.01% a payment gives at most 10.95% a year,
        // while Binance PEPE-USDT history would make it deeply negative.
        Assert.InRange(pair.SpreadApr7d!.Value, 0.01m, 10.95m);
        foreach (var symbol in new[] { "pepe", "1000PEPE", "PEPE-USDT", "1000pepe-usdt" })
            Assert.Single(await handler.HandleAsync(new GetFundingArbitrageQuery(symbol, null), token));
        Assert.Empty(await handler.HandleAsync(new GetFundingArbitrageQuery("1000PEP", null), token));
    }

    [Fact]
    public async Task Pairs_SkipLegsWhosePricesPerCoinDiverge()
    {
        var current = new StubCurrentMarketDataModule(
        [
            // One name, two assets: a token on Binance, a stock on Bybit.
            TestCurrentRate.Create("Binance", "BB-USDT", 0.1m, 0.0001m, 10.95m),
            TestCurrentRate.Create("Bybit", "BB-USDT", 150m, -0.0001m, -10.95m),
            // A meme coin per thousand on Binance against a different asset priced like a stock.
            TestCurrentRate.Create("Binance", "1000CAT-USDT", 0.005m, 0.0001m, 10.95m),
            TestCurrentRate.Create("OKX", "CAT-USDT", 559m, -0.0001m, -10.95m),
            // Within the limit of 1.5: kept, however large the spread.
            TestCurrentRate.Create("Binance", "ETH-USDT", 100m, 0.0001m, 10.95m),
            TestCurrentRate.Create("Bybit", "ETH-USDT", 150m, -0.0001m, -10.95m)
        ]);
        var handler = CreateHandler(current, new FundingArbitrageOptions());
        var futures = new GetFuturesArbitrageHandler(
            Quotes(current));
        var token = TestContext.Current.CancellationToken;

        Assert.Equal("ETH-USDT", Assert.Single(await handler.HandleAsync(new GetFundingArbitrageQuery(null, null), token)).Symbol);
        Assert.Equal("ETH-USDT", Assert.Single(await futures.HandleAsync(new GetFuturesArbitrageQuery(null, null, null, null), token)).Symbol);
    }

    [Fact]
    public async Task Pairs_KeepCoinAndStockOfOneTickerApartEvenAtSimilarPrices()
    {
        var current = new StubCurrentMarketDataModule(
        [
            // C: a coin on Binance and Bybit, Citigroup as CSTOCK on Bybit and C on OKX. The prices are
            // made close enough to pass the price check: only the class keeps the assets apart.
            TestCurrentRate.Create("Binance", "C-USDT", 100m, 0.0001m, 10.95m),
            TestCurrentRate.Create("Bybit", "C-USDT", 100m, -0.0001m, -10.95m),
            TestCurrentRate.Create("Bybit", "CSTOCK-USDT", 110m, 0.0002m, 21.9m) with { AssetType = AssetType.Stock },
            TestCurrentRate.Create("OKX", "C-USDT", 110m, -0.0002m, -21.9m) with { AssetType = AssetType.Stock },
            // Pre-IPO labelled a stock by one exchange and Other by another is still one asset.
            TestCurrentRate.Create("Binance", "OPENAI-USDT", 900m, 0.0001m, 10.95m) with { AssetType = AssetType.Other },
            TestCurrentRate.Create("OKX", "OPENAI-USDT", 905m, -0.0001m, -10.95m) with { AssetType = AssetType.Stock }
        ]);
        var handler = CreateHandler(current, new FundingArbitrageOptions());

        var pairs = await handler.HandleAsync(new GetFundingArbitrageQuery(null, null), TestContext.Current.CancellationToken);

        Assert.Equal(
            ["C-USDT Binance/Bybit crypto", "C-USDT Bybit/OKX stock", "OPENAI-USDT Binance/OKX other"],
            pairs.Select(pair => $"{pair.Symbol} {pair.ExchangeA}/{pair.ExchangeB} {pair.AssetType}").Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Pairs_MatchCoinListedUnderDifferentTickers()
    {
        var current = new StubCurrentMarketDataModule(
        [
            TestCurrentRate.Create("Bybit", "PUMPFUN-USDT", 0.0023m, 0.0001m, 10.95m),
            TestCurrentRate.Create("OKX", "PUMP-USDT", 0.0023m, -0.0001m, -10.95m),
            // Caterpillar: CAT on Binance, CATSTOCK on Bybit. The meme coin 1000CAT stays apart.
            TestCurrentRate.Create("Binance", "CAT-USDT", 563m, 0.0001m, 10.95m) with { AssetType = AssetType.Stock },
            TestCurrentRate.Create("Bybit", "CATSTOCK-USDT", 564m, -0.0001m, -10.95m) with { AssetType = AssetType.Stock },
            TestCurrentRate.Create("Binance", "1000CAT-USDT", 0.00117m, 0.0002m, 21.9m),
            TestCurrentRate.Create("Bybit", "1000CAT-USDT", 0.00117m, -0.0001m, -10.95m)
        ]);
        var handler = CreateHandler(current, new FundingArbitrageOptions());
        var token = TestContext.Current.CancellationToken;

        var pairs = await handler.HandleAsync(new GetFundingArbitrageQuery(null, null), token);

        Assert.Equal(
            ["1000CAT-USDT 1000CAT-USDT/1000CAT-USDT", "CAT-USDT CAT-USDT/CATSTOCK-USDT", "PUMP-USDT PUMPFUN-USDT/PUMP-USDT"],
            pairs.Select(pair => $"{pair.Symbol} {pair.SymbolA}/{pair.SymbolB}").Order(StringComparer.Ordinal));
        Assert.All(pairs, pair => Assert.Equal((1, 1), (pair.MultiplierA, pair.MultiplierB)));
        Assert.Single(await handler.HandleAsync(new GetFundingArbitrageQuery("pumpfun", null), token));
        Assert.Equal("https://www.bybit.com/trade/usdt/PUMPFUNUSDT",
            pairs.Single(pair => pair.Symbol == "PUMP-USDT").ExchangeAUrl);
    }

    [Fact]
    public async Task Coins_ListPairedCoinsUnderCommonNames()
    {
        var current = new StubCurrentMarketDataModule(
        [
            TestCurrentRate.Create("Binance", "1000PEPE-USDT", 0.0062m, 0.0001m, 10.95m),
            TestCurrentRate.Create("OKX", "PEPE-USDT", 0.0000062m, -0.0001m, -10.95m),
            TestCurrentRate.Create("Bybit", "PUMPFUN-USDT", 0.0023m, 0.0001m, 10.95m),
            TestCurrentRate.Create("OKX", "PUMP-USDT", 0.0023m, -0.0001m, -10.95m),
            TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0.0001m, 10.95m),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 100m, 0.0001m, 10.95m),
            // Listed on one exchange only: nothing to pair.
            TestCurrentRate.Create("Binance", "SOLO-USDT", 1m, 0.0001m, 10.95m),
            // One ticker, two assets: the price guard keeps them apart.
            TestCurrentRate.Create("Binance", "BB-USDT", 0.1m, 0.0001m, 10.95m),
            TestCurrentRate.Create("Bybit", "BB-USDT", 150m, -0.0001m, -10.95m)
        ]);
        var handler = new GetArbitrageCoinsHandler(
            Quotes(current));

        var coins = await handler.HandleAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["BTC-USDT", "PEPE-USDT", "PUMP-USDT"], coins);
    }

    [Fact]
    public async Task Futures_ComparesPricesPerCoin()
    {
        var current = new StubCurrentMarketDataModule(
        [
            TestCurrentRate.Create("Bybit", "10000SATS-USDT", 0.0004m, 0m, 0m),
            TestCurrentRate.Create("OKX", "SATS-USDT", 0.000000039m, 0m, 0m)
        ]);
        var handler = new GetFuturesArbitrageHandler(
            Quotes(current));

        var pair = Assert.Single(await handler.HandleAsync(
            new GetFuturesArbitrageQuery("SATS", null, null, null), TestContext.Current.CancellationToken));

        Assert.Equal(("SATS-USDT", 10_000, 1), (pair.Symbol, pair.MultiplierA, pair.MultiplierB));
        Assert.Equal("Bybit", pair.ShortExchange);
        Assert.Equal(0.000000001m, pair.PriceSpread);
        Assert.Equal(100m * 0.000000001m / 0.0000000395m, pair.PriceSpreadPercent);
    }

    private static IEnumerable<FundingPaymentView> Payments(string exchange, string symbol, DateTimeOffset now, decimal rate) =>
        Enumerable.Range(1, 30).Select(index => new FundingPaymentView(
            ExchangeId.Parse(exchange), Symbol.Create(symbol), now.AddHours(-8 * index), rate));

    private sealed class StubHistoricalRatesModule(IReadOnlyList<FundingPaymentView> payments) : IHistoricalRatesModule
    {
        public bool Fail { get; set; }

        public Task<IReadOnlyList<FundingPaymentView>> GetPaymentsAsync(
            DateTimeOffset since,
            DateTimeOffset until,
            CancellationToken cancellationToken) =>
            Fail
                ? Task.FromException<IReadOnlyList<FundingPaymentView>>(new InvalidOperationException("Database is down"))
                : Task.FromResult<IReadOnlyList<FundingPaymentView>>(
                    payments.Where(payment => payment.FundingTime > since && payment.FundingTime <= until).ToList());
    }

    private sealed class StubCurrentMarketDataModule(IReadOnlyList<CurrentMarketDataView> rates) : ICurrentMarketDataModule
    {
        public IReadOnlyList<CurrentMarketDataView> Rates { get; set; } = rates;

        public Task<IReadOnlyList<CurrentMarketDataView>> GetCurrentMarketDataAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Rates);
    }

    private static GetFundingArbitrageHandler CreateHandler(
        ICurrentMarketDataModule currentMarketData,
        FundingArbitrageOptions options,
        FundingHistoryCache? history = null) =>
        new(Quotes(currentMarketData, options, history));

    private static ArbitrageQuotes Quotes(
        ICurrentMarketDataModule currentMarketData,
        FundingArbitrageOptions? options = null,
        FundingHistoryCache? history = null,
        TimeProvider? time = null) =>
        new(currentMarketData, new ArbitrageSnapshotCache(
            Options.Create(options ?? new FundingArbitrageOptions()),
            history ?? History(null),
            time ?? TimeProvider.System));

    private static FundingHistoryCache History(IHistoricalRatesModule? module)
    {
        var services = new ServiceCollection();
        if (module is not null)
            services.AddSingleton(module);
        return new FundingHistoryCache(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), TimeProvider.System,
            NullLogger<FundingHistoryCache>.Instance);
    }

    private static class TestCurrentRate
    {
        public static CurrentMarketDataView Create(
            string exchange,
            string symbol,
            decimal markPrice,
            decimal fundingRate,
            decimal apr,
            DateTimeOffset? lastSeenOnUtc = null,
            int? intervalHours = 8) => new(
            ExchangeId.Parse(exchange),
            Symbol.Create(symbol),
            markPrice,
            fundingRate,
            intervalHours,
            DateTimeOffset.UtcNow.AddHours(1),
            lastSeenOnUtc ?? DateTimeOffset.UtcNow,
            apr) { BidPrice = markPrice, AskPrice = markPrice };
    }
}
