using FundingMonitor.Arbitrage.GetFundingArbitrage;
using FundingMonitor.Arbitrage.UnitTests.TestData;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace FundingMonitor.Arbitrage.UnitTests.GetFundingArbitrage;

public sealed class GetFundingArbitrageHandlerTests
{
    [Fact]
    public async Task HandleAsync_ExcludesOnlyIncompleteLegsAndExpiresAfterPaymentGrace()
    {
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var payment = time.GetUtcNow().AddSeconds(10);
        var current = new StubCurrentMarketDataModule([
            Quotes.Create("Binance", "BTC-USDT", 100m, 0m, 0m, time.GetUtcNow())
                with { NextFundingTime = payment },
            Quotes.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m, time.GetUtcNow()),
            Quotes.Create("OKX", "BTC-USDT", 101m, 0.001m, 109.5m, time.GetUtcNow())
                with { AskPrice = null }
        ]);
        var handler = ArbitrageServices.FundingHandler(current, time: time);
        var token = TestContext.Current.CancellationToken;

        var pair = Assert.Single(await handler.HandleAsync(new GetFundingArbitrageQuery(null, null), token));
        Assert.Equal("Binance", pair.ShortExchange);
        Assert.Equal("Bybit", pair.LongExchange);

        // The quotes have not changed, so the snapshot is the same: the payment is checked on every request.
        // Exchanges report the passed payment for a few seconds, so the pair stays for the grace period.
        time.SetUtcNow(payment);
        Assert.Single(await handler.HandleAsync(new GetFundingArbitrageQuery(null, null), token));
        time.SetUtcNow(payment + FundingArbitrageOpportunity.SettlementGrace);
        Assert.Empty(await handler.HandleAsync(new GetFundingArbitrageQuery(null, null), token));
    }

    [Fact]
    public async Task HandleAsync_JustPaidLeg_ShowsItsFollowingPayment()
    {
        // Bybit INIT 24.12: 8 s after the 19:00 payment the exchange still reported 19:00 as the next one.
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var paid = time.GetUtcNow().AddSeconds(-8);
        var current = new StubCurrentMarketDataModule([
            Quotes.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m, time.GetUtcNow()),
            Quotes.Create("Bybit", "BTC-USDT", 99m, -0.001m, -876m, time.GetUtcNow(), intervalHours: 1)
                with { NextFundingTime = paid }
        ]);
        var handler = ArbitrageServices.FundingHandler(current, time: time);

        var pair = Assert.Single(await handler.HandleAsync(new GetFundingArbitrageQuery(null, null), TestContext.Current.CancellationToken));
        Assert.Equal("Bybit", pair.ExchangeB);
        Assert.Equal(paid.AddHours(1), pair.NextFundingTimeB);
    }

    [Fact]
    public async Task HandleAsync_TwoFreshExchanges_ReturnsCalculatedOpportunity()
    {
        var current = new StubCurrentMarketDataModule(
        [
            Quotes.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m),
            Quotes.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m)
        ]);
        var handler = ArbitrageServices.FundingHandler(current);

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
            Quotes.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m, binanceSeen),
            Quotes.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m, bybitSeen)
        ]);
        var handler = ArbitrageServices.FundingHandler(current);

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
            Quotes.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m) with
                { Volume24hUsd = 5_000_000m, OpenInterestUsd = 2_000_000m, FundingRateCap = 0.02m, FundingRateFloor = -0.015m },
            Quotes.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m) with { Volume24hUsd = 300_000m }
        ]);
        var handler = ArbitrageServices.FundingHandler(current);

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
            Quotes.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m) with { Volume24hUsd = 5_000_000m },
            Quotes.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m) with { Volume24hUsd = 1_000_000m },
            Quotes.Create("OKX", "BTC-USDT", 99m, -0.001m, -109.5m)
        ]);
        var handler = ArbitrageServices.FundingHandler(current);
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
            Quotes.Create("Binance", "BTC-USDT", 100m, 0m, 0m),
            Quotes.Create("Bybit", "BTC-USDT", 99m, 0m, 0m),
            Quotes.Create("OKX", "BTC-USDT", 99m, 0.0001m, 10.95m)
        ]);
        var handler = ArbitrageServices.FundingHandler(current);

        var result = await handler.HandleAsync(new GetFundingArbitrageQuery(null, null), TestContext.Current.CancellationToken);

        // Binance–Bybit earns nothing; both pairs with OKX stay.
        Assert.Equal(2, result.Count);
        Assert.All(result, opportunity => Assert.Contains("OKX", new[] { opportunity.ExchangeA, opportunity.ExchangeB }));
    }

    [Fact]
    public async Task HandleAsync_AppliesAllFiltersAndInclusiveBoundaries()
    {
        var current = new StubCurrentMarketDataModule(
        [
            Quotes.Create("Binance", "BTC-USDT", 99m, 0.00002m, 3m),
            Quotes.Create("Bybit", "BTC-USDT", 101m, 0.00001m, 1m),
            Quotes.Create("OKX", "BTC-USDT", 101m, 0.00001m, 1m, intervalHours: 4),
            Quotes.Create("Binance", "ETH-USDT", 99m, 0.00002m, 3m),
            Quotes.Create("Bybit", "ETH-USDT", 101m, 0.00001m, 1m)
        ]);
        var handler = ArbitrageServices.FundingHandler(current);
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
            Quotes.Create("Binance", "BTC-USDT", 99m, 0.00001m, 1m),
            Quotes.Create("Bybit", "BTC-USDT", 101m, 0.00002m, 3m),
            Quotes.Create("OKX", "BTC-USDT", 0m, 0.00003m, 4m)
        ]);
        var handler = ArbitrageServices.FundingHandler(current);
        var query = new GetFundingArbitrageQuery(null, null, MaxAdversePriceSpreadPercent: 0m);

        var match = Assert.Single(await handler.HandleAsync(query, TestContext.Current.CancellationToken));
        Assert.Equal(2m, match.PriceSpreadPercent);
    }

    [Fact]
    public async Task HandleAsync_UnknownIntervalIsExcluded()
    {
        var current = new StubCurrentMarketDataModule(
        [
            Quotes.Create("Binance", "BTC-USDT", 101m, 0.00002m, 3m),
            Quotes.Create("Bybit", "BTC-USDT", 99m, 0.00001m, 0m, intervalHours: null)
        ]);
        var handler = ArbitrageServices.FundingHandler(current);
        var token = TestContext.Current.CancellationToken;
        var query = new GetFundingArbitrageQuery(null, null);

        Assert.Empty(await handler.HandleAsync(query, token));
        Assert.Empty(await handler.HandleAsync(query with { MinAprPercent = 0m }, token));
        Assert.Empty(await handler.HandleAsync(query with { MaxAdversePriceSpreadPercent = 0m }, token));
        Assert.Empty(await handler.HandleAsync(query with { SameFundingIntervalOnly = true }, token));
    }
}
