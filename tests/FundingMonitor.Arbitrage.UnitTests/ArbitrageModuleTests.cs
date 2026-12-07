using FundingMonitor.Arbitrage.GetFundingArbitrage;
using FundingMonitor.Arbitrage.GetFuturesArbitrage;
using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace FundingMonitor.Arbitrage.UnitTests;

public sealed class ArbitrageModuleTests
{
    [Fact]
    public async Task SeparateRequests_RecalculatePairsInStableOrder()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ICurrentMarketDataModule>(new StubCurrentMarketDataModule([
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m, true),
            TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m, true)
        ]));
        services.AddArbitrageModule(new ConfigurationManager());
        using var provider = services.BuildServiceProvider();
        using var firstScope = provider.CreateScope();
        using var secondScope = provider.CreateScope();
        var token = TestContext.Current.CancellationToken;

        var first = await firstScope.ServiceProvider.GetRequiredService<FundingArbitrageDetector>().DetectAsync(token);
        var second = await secondScope.ServiceProvider.GetRequiredService<FundingArbitrageDetector>().DetectAsync(token);

        Assert.NotSame(first, second);
        var pair = Assert.Single(first);
        Assert.Equal(ExchangeId.Parse("Binance"), pair.A.Exchange);
        Assert.Equal(ExchangeId.Parse("Bybit"), pair.B.Exchange);
        Assert.Equal(pair, Assert.Single(second));
    }

    [Fact]
    public async Task DetectAsync_DropsRatesWhenTheyBecomeStale()
    {
        var time = new MutableTimeProvider { Now = DateTimeOffset.UtcNow };
        var current = new StubCurrentMarketDataModule([
            TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m, true, time.Now),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m, true, time.Now)
        ]);
        var detector = new FundingArbitrageDetector(
            new ArbitrageQuotes(current, Options.Create(new FundingArbitrageOptions()), time));
        var token = TestContext.Current.CancellationToken;
        Assert.Single(await detector.DetectAsync(token));

        time.Now = time.Now.AddMinutes(6);

        Assert.Empty(await detector.DetectAsync(token));
    }

    [Fact]
    public async Task DetectAsync_ExcludesOnlyIncompleteLegsAndExpiresAtPayment()
    {
        var time = new MutableTimeProvider { Now = DateTimeOffset.UtcNow };
        var payment = time.Now.AddSeconds(10);
        var current = new StubCurrentMarketDataModule([
            TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0m, 0m, true, time.Now)
                with { NextFundingTime = payment },
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m, true, time.Now),
            TestCurrentRate.Create("OKX", "BTC-USDT", 101m, 0.001m, 109.5m, true, time.Now)
                with { AskPrice = null }
        ]);
        var detector = new FundingArbitrageDetector(
            new ArbitrageQuotes(current, Options.Create(new FundingArbitrageOptions()), time));
        var token = TestContext.Current.CancellationToken;

        var pair = Assert.Single(await detector.DetectAsync(token));
        Assert.Equal(ExchangeId.Parse("Binance"), pair.Short.Exchange);
        Assert.Equal(ExchangeId.Parse("Bybit"), pair.Long.Exchange);

        time.Now = payment;
        Assert.Empty(await detector.DetectAsync(token));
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
            TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m, true),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m, true)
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
            TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m, true, binanceSeen),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m, true, bybitSeen)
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
            TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m, true) with
                { Volume24hUsd = 5_000_000m, OpenInterestUsd = 2_000_000m, FundingRateCap = 0.02m, FundingRateFloor = -0.015m },
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m, true) with { Volume24hUsd = 300_000m }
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
    public async Task HandleAsync_MinVolume_KeepsPairsWhereBothLegsTradeEnough()
    {
        var current = new StubCurrentMarketDataModule(
        [
            TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m, true) with { Volume24hUsd = 5_000_000m },
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m, true) with { Volume24hUsd = 1_000_000m },
            TestCurrentRate.Create("OKX", "BTC-USDT", 99m, -0.001m, -109.5m, true)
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
            TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0m, 0m, true),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, 0m, 0m, true),
            TestCurrentRate.Create("OKX", "BTC-USDT", 99m, 0.0001m, 10.95m, true)
        ]);
        var handler = CreateHandler(current, new FundingArbitrageOptions());

        var result = await handler.HandleAsync(new GetFundingArbitrageQuery(null, null), TestContext.Current.CancellationToken);

        // Binance–Bybit earns nothing; both pairs with OKX stay.
        Assert.Equal(2, result.Count);
        Assert.All(result, opportunity => Assert.Contains("OKX", new[] { opportunity.ExchangeA, opportunity.ExchangeB }));
    }

    [Fact]
    public async Task HandleAsync_InactiveRate_ReturnsEmpty()
    {
        var current = new StubCurrentMarketDataModule(
        [
            TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m, false),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m, true)
        ]);
        var handler = CreateHandler(current, new FundingArbitrageOptions());

        var result = await handler.HandleAsync(
            new GetFundingArbitrageQuery(null, null), TestContext.Current.CancellationToken);

        Assert.Empty(result);
    }

    [Fact]
    public async Task HandleAsync_StaleRate_ReturnsEmpty()
    {
        var current = new StubCurrentMarketDataModule(
        [
            TestCurrentRate.Create(
                "Binance",
                "BTC-USDT",
                100m,
                0.001m,
                109.5m,
                true,
                DateTimeOffset.UtcNow.AddMinutes(-6)),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m, true)
        ]);
        var handler = CreateHandler(current, new FundingArbitrageOptions());

        var result = await handler.HandleAsync(
            new GetFundingArbitrageQuery(null, null), TestContext.Current.CancellationToken);

        Assert.Empty(result);
    }

    [Fact]
    public async Task HandleAsync_ResultCannotBeMutated()
    {
        var current = new StubCurrentMarketDataModule(
        [
            TestCurrentRate.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m, true),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m, true)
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
            TestCurrentRate.Create("Binance", "BTC-USDT", 99m, 0.00002m, 3m, true),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 101m, 0.00001m, 1m, true),
            TestCurrentRate.Create("OKX", "BTC-USDT", 101m, 0.00001m, 1m, true, intervalHours: 4),
            TestCurrentRate.Create("Binance", "ETH-USDT", 99m, 0.00002m, 3m, true),
            TestCurrentRate.Create("Bybit", "ETH-USDT", 101m, 0.00001m, 1m, true)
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
            TestCurrentRate.Create("Binance", "BTC-USDT", 99m, 0.00001m, 1m, true),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 101m, 0.00002m, 3m, true),
            TestCurrentRate.Create("OKX", "BTC-USDT", 0m, 0.00003m, 4m, true)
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
            TestCurrentRate.Create("Binance", "BTC-USDT", 101m, 0.00002m, 3m, true),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 99m, 0.00001m, 0m, true, intervalHours: null)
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
            TestCurrentRate.Create("Binance", "BTC-USDT", 99m, 0.00002m, 10m, true),
            TestCurrentRate.Create("Bybit", "BTC-USDT", 101m, 0.00001m, 2m, true),
            TestCurrentRate.Create("OKX", "BTC-USDT", 100m, 0.00001m, 2m, true)
                with { BidPrice = 99m, AskPrice = 101m }
        ]);
        var handler = new GetFuturesArbitrageHandler(
            new ArbitrageQuotes(current, Options.Create(new FundingArbitrageOptions()), TimeProvider.System));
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
            TestCurrentRate.Create("Binance", "BTC-USDT", 99m, 0m, 0m, true)
                with { FundingRate = null },
            TestCurrentRate.Create("Bybit", "BTC-USDT", 101m, 0m, 0m, true)
                with { NextFundingTime = null }
        ]);
        var handler = new GetFuturesArbitrageHandler(
            new ArbitrageQuotes(current, Options.Create(new FundingArbitrageOptions()), TimeProvider.System));
        var query = new GetFuturesArbitrageQuery(null, null, null, null);
        var token = TestContext.Current.CancellationToken;

        Assert.Null(Assert.Single(await handler.HandleAsync(query, token)).AprSpread);
        Assert.Empty(await handler.HandleAsync(query with { MaxAdverseAprPercent = 100m }, token));
    }

    private sealed class StubCurrentMarketDataModule(IReadOnlyList<CurrentMarketDataView> rates) : ICurrentMarketDataModule
    {
        public Task<IReadOnlyList<CurrentMarketDataView>> GetCurrentMarketDataAsync(
            CurrentMarketDataQuery query,
            CancellationToken cancellationToken) => Task.FromResult(rates);
    }

    private static GetFundingArbitrageHandler CreateHandler(
        ICurrentMarketDataModule currentMarketData,
        FundingArbitrageOptions options) =>
        new(
            new FundingArbitrageDetector(new ArbitrageQuotes(currentMarketData, Options.Create(options), TimeProvider.System)));

    private static class TestCurrentRate
    {
        public static CurrentMarketDataView Create(
            string exchange,
            string symbol,
            decimal markPrice,
            decimal fundingRate,
            decimal apr,
            bool isActive,
            DateTimeOffset? lastSeenOnUtc = null,
            int? intervalHours = 8) => new(
            ExchangeId.Parse(exchange),
            Symbol.Create(symbol),
            markPrice,
            markPrice,
            fundingRate,
            intervalHours,
            DateTimeOffset.UtcNow.AddHours(1),
            lastSeenOnUtc ?? DateTimeOffset.UtcNow,
            isActive,
            apr) { BidPrice = markPrice, AskPrice = markPrice };
    }
}
