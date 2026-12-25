using FundingMonitor.Arbitrage.GetFuturesArbitrage;
using FundingMonitor.Arbitrage.UnitTests.TestData;
using FundingMonitor.SharedKernel;
using Xunit;

namespace FundingMonitor.Arbitrage.UnitTests.GetFuturesArbitrage;

public sealed class GetFuturesArbitrageHandlerTests
{
    [Fact]
    public async Task HandleAsync_SelectsPriceDirectionAndAppliesInclusiveFilters()
    {
        var current = new StubCurrentMarketDataModule(
        [
            Quotes.Create("Binance", "BTC-USDT", 99m, 0.00002m, 10m),
            Quotes.Create("Bybit", "BTC-USDT", 101m, 0.00001m, 2m),
            Quotes.Create("OKX", "BTC-USDT", 100m, 0.00001m, 2m)
                with { BidPrice = 99m, AskPrice = 101m }
        ]);
        var handler = ArbitrageServices.FuturesHandler(current);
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
    public async Task HandleAsync_UnknownApr_IsAvailableOnlyWithoutAprLimit()
    {
        var current = new StubCurrentMarketDataModule(
        [
            Quotes.Create("Binance", "BTC-USDT", 99m, 0m, 0m)
                with { FundingRate = null },
            Quotes.Create("Bybit", "BTC-USDT", 101m, 0m, 0m)
                with { NextFundingTime = null }
        ]);
        var handler = ArbitrageServices.FuturesHandler(current);
        var query = new GetFuturesArbitrageQuery(null, null, null, null);
        var token = TestContext.Current.CancellationToken;

        Assert.Null(Assert.Single(await handler.HandleAsync(query, token)).AprSpread);
        Assert.Empty(await handler.HandleAsync(query with { MaxAdverseAprPercent = 100m }, token));
    }

    [Fact]
    public async Task HandleAsync_ComparesPricesPerCoin()
    {
        var current = new StubCurrentMarketDataModule(
        [
            Quotes.Create("Bybit", "10000SATS-USDT", 0.0004m, 0m, 0m),
            Quotes.Create("OKX", "SATS-USDT", 0.000000039m, 0m, 0m)
        ]);
        var handler = ArbitrageServices.FuturesHandler(current);

        var pair = Assert.Single(await handler.HandleAsync(
            new GetFuturesArbitrageQuery("SATS", null, null, null), TestContext.Current.CancellationToken));

        Assert.Equal(("SATS-USDT", 10_000, 1), (pair.Symbol, pair.MultiplierA, pair.MultiplierB));
        Assert.Equal("Bybit", pair.ShortExchange);
        Assert.Equal(0.000000001m, pair.PriceSpread);
        Assert.Equal(100m * 0.000000001m / 0.0000000395m, pair.PriceSpreadPercent);
    }
}
