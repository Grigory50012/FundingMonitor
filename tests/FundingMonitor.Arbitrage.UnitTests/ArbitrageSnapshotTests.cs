using FundingMonitor.Arbitrage.GetFundingArbitrage;
using FundingMonitor.Arbitrage.GetFuturesArbitrage;
using FundingMonitor.Arbitrage.UnitTests.TestData;
using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FundingMonitor.Arbitrage.UnitTests;

/// <summary>What both tables are built from: which legs form a pair and when the snapshot is rebuilt.</summary>
public sealed class ArbitrageSnapshotTests
{
    [Fact]
    public async Task SeparateRequests_ShareSnapshotUntilQuotesChange()
    {
        var binance = Quotes.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m);
        var current = new StubCurrentMarketDataModule([
            Quotes.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m),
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
    public async Task ConcurrentRequests_ShareOneRebuild()
    {
        var current = new StubCurrentMarketDataModule([
            Quotes.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m),
            Quotes.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m)
        ]);
        using var clock = new BlockingClock();
        var quotes = ArbitrageServices.Quotes(current, time: clock);
        var token = TestContext.Current.CancellationToken;

        // The other requests arrive while the first one is still building the snapshot.
        var first = Task.Run(() => quotes.GetSnapshotAsync(token), token);
        Assert.True(clock.Entered.Wait(TimeSpan.FromSeconds(5), token));
        var others = Enumerable.Range(0, 5).Select(_ => quotes.GetSnapshotAsync(token)).ToArray();
        Assert.All(others, request => Assert.False(request.IsCompleted));
        clock.Release.Set();

        var snapshot = await first;
        Assert.All(await Task.WhenAll(others), other => Assert.Same(snapshot, other));
        Assert.Equal(1, clock.Reads);
    }

    [Fact]
    public async Task Pairs_MatchCoinListedPerThousandWithSingleCoin()
    {
        var now = DateTimeOffset.UtcNow;
        var current = new StubCurrentMarketDataModule(
        [
            Quotes.Create("Binance", "1000PEPE-USDT", 0.0101m, 0.0002m, 21.9m, now),
            Quotes.Create("OKX", "PEPE-USDT", 0.00001m, 0.0001m, 10.95m, now)
        ]);
        var history = new StubHistoricalRatesModule(
        [
            .. Payments.Create("Binance", "1000PEPE-USDT", now, 0.0002m),
            .. Payments.Create("OKX", "PEPE-USDT", now, 0.0001m),
            // The coin's own symbol on Binance is another asset: its history must not be used.
            .. Payments.Create("Binance", "PEPE-USDT", now, -0.01m)
        ]);
        var cache = ArbitrageServices.History(history);
        var token = TestContext.Current.CancellationToken;
        await cache.ReloadAsync(token);
        var handler = ArbitrageServices.FundingHandler(current, cache);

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
            Quotes.Create("Binance", "BB-USDT", 0.1m, 0.0001m, 10.95m),
            Quotes.Create("Bybit", "BB-USDT", 150m, -0.0001m, -10.95m),
            // A meme coin per thousand on Binance against a different asset priced like a stock.
            Quotes.Create("Binance", "1000CAT-USDT", 0.005m, 0.0001m, 10.95m),
            Quotes.Create("OKX", "CAT-USDT", 559m, -0.0001m, -10.95m),
            // Within the limit of 1.5: kept, however large the spread.
            Quotes.Create("Binance", "ETH-USDT", 100m, 0.0001m, 10.95m),
            Quotes.Create("Bybit", "ETH-USDT", 150m, -0.0001m, -10.95m)
        ]);
        var handler = ArbitrageServices.FundingHandler(current);
        var futures = ArbitrageServices.FuturesHandler(current);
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
            Quotes.Create("Binance", "C-USDT", 100m, 0.0001m, 10.95m),
            Quotes.Create("Bybit", "C-USDT", 100m, -0.0001m, -10.95m),
            Quotes.Create("Bybit", "CSTOCK-USDT", 110m, 0.0002m, 21.9m) with { AssetType = AssetType.Stock },
            Quotes.Create("OKX", "C-USDT", 110m, -0.0002m, -21.9m) with { AssetType = AssetType.Stock },
            // Pre-IPO labelled a stock by one exchange and Other by another is still one asset.
            Quotes.Create("Binance", "OPENAI-USDT", 900m, 0.0001m, 10.95m) with { AssetType = AssetType.Other },
            Quotes.Create("OKX", "OPENAI-USDT", 905m, -0.0001m, -10.95m) with { AssetType = AssetType.Stock }
        ]);
        var handler = ArbitrageServices.FundingHandler(current);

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
            Quotes.Create("Bybit", "PUMPFUN-USDT", 0.0023m, 0.0001m, 10.95m),
            Quotes.Create("OKX", "PUMP-USDT", 0.0023m, -0.0001m, -10.95m),
            // Caterpillar: CAT on Binance, CATSTOCK on Bybit. The meme coin 1000CAT stays apart.
            Quotes.Create("Binance", "CAT-USDT", 563m, 0.0001m, 10.95m) with { AssetType = AssetType.Stock },
            Quotes.Create("Bybit", "CATSTOCK-USDT", 564m, -0.0001m, -10.95m) with { AssetType = AssetType.Stock },
            Quotes.Create("Binance", "1000CAT-USDT", 0.00117m, 0.0002m, 21.9m),
            Quotes.Create("Bybit", "1000CAT-USDT", 0.00117m, -0.0001m, -10.95m)
        ]);
        var handler = ArbitrageServices.FundingHandler(current);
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
    public async Task BothTables_ReturnAnnouncedDelistingOfEachLeg()
    {
        var delisting = new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);
        var current = new StubCurrentMarketDataModule(
        [
            Quotes.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m) with { DelistingOnUtc = delisting },
            Quotes.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m)
        ]);
        var token = TestContext.Current.CancellationToken;

        var funding = Assert.Single(await ArbitrageServices.FundingHandler(current)
            .HandleAsync(new GetFundingArbitrageQuery(null, null), token));
        var futures = Assert.Single(await ArbitrageServices.FuturesHandler(current)
            .HandleAsync(new GetFuturesArbitrageQuery(null, null, null, null), token));

        Assert.Equal(delisting, funding.DelistingOnUtcA);
        Assert.Null(funding.DelistingOnUtcB);
        Assert.Equal(delisting, futures.DelistingOnUtcA);
        Assert.Null(futures.DelistingOnUtcB);
    }

    [Fact]
    public async Task BothTables_FilterByAssetType()
    {
        var current = new StubCurrentMarketDataModule(
        [
            Quotes.Create("Bybit", "AAPL-USDT", 100m, 0.001m, 109.5m) with { AssetType = AssetType.Stock },
            Quotes.Create("OKX", "AAPL-USDT", 99m, -0.001m, -109.5m) with { AssetType = AssetType.Stock },
            Quotes.Create("Binance", "BTC-USDT", 100m, 0.001m, 109.5m),
            Quotes.Create("Bybit", "BTC-USDT", 99m, -0.001m, -109.5m)
        ]);
        var token = TestContext.Current.CancellationToken;
        var funding = ArbitrageServices.FundingHandler(current);
        var futures = ArbitrageServices.FuturesHandler(current);

        var all = await funding.HandleAsync(new GetFundingArbitrageQuery(null, null), token);
        Assert.Equal("stock", Assert.Single(all, pair => pair.Symbol == "AAPL-USDT").AssetType);
        Assert.Equal("crypto", Assert.Single(all, pair => pair.Symbol == "BTC-USDT").AssetType);

        var stocks = await funding.HandleAsync(new GetFundingArbitrageQuery(null, null, AssetType: AssetType.Stock), token);
        Assert.Equal("AAPL-USDT", Assert.Single(stocks).Symbol);
        var cryptoFutures = await futures.HandleAsync(
            new GetFuturesArbitrageQuery(null, null, null, null, AssetType: AssetType.Crypto), token);
        Assert.Equal("BTC-USDT", Assert.Single(cryptoFutures).Symbol);
    }

    /// <summary>A rebuild reads the clock once; the read holds the rebuild until it is released.</summary>
    private sealed class BlockingClock : TimeProvider, IDisposable
    {
        private int _reads;
        public int Reads => _reads;
        public ManualResetEventSlim Entered { get; } = new();
        public ManualResetEventSlim Release { get; } = new();

        public override DateTimeOffset GetUtcNow()
        {
            Interlocked.Increment(ref _reads);
            Entered.Set();
            Release.Wait(TimeSpan.FromSeconds(5));
            return DateTimeOffset.UtcNow;
        }

        public void Dispose()
        {
            Entered.Dispose();
            Release.Dispose();
        }
    }
}
