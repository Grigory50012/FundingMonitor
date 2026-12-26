using FundingMonitor.CurrentMarketData.CollectCurrentMarketData;
using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.CurrentMarketData.GetCurrentMarketData;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace FundingMonitor.CurrentMarketData.UnitTests.GetCurrentMarketData;

public sealed class CurrentMarketDataReaderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
    private static readonly ExchangeId Binance = ExchangeId.Parse("Binance");
    private static readonly ExchangeId Okx = ExchangeId.Parse("OKX");

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly CurrentMarketDataStore _store;
    private readonly CurrentMarketDataReader _reader;

    public CurrentMarketDataReaderTests()
    {
        _store = new CurrentMarketDataStore(_clock, Options.Create(new CurrentDataCollectionOptions
        {
            DeactivateMissingAfterMinutes = 5
        }));
        _reader = new CurrentMarketDataReader(_store);
    }

    [Fact]
    public void ToView_KnownRateAndInterval_AnnualizesRate()
    {
        var view = CurrentMarketDataReader.ToView(Quote(Binance, "BTC-USDT", rate: 0.0001m, interval: 8));

        Assert.Equal(10.95m, view.Apr);
        Assert.Equal("BTC-USDT", view.Symbol.Value);
        Assert.Equal(99m, view.BidPrice);
    }

    [Theory]
    [InlineData(null, 8)]
    [InlineData(0.0001, null)]
    [InlineData(0.0001, 0)]
    public void ToView_MissingRateOrInterval_ReturnsZeroApr(double? rate, int? intervalHours) =>
        Assert.Equal(0m, CurrentMarketDataReader.ToView(
            Quote(Binance, "BTC-USDT", rate: (decimal?)rate, interval: intervalHours)).Apr);

    [Fact]
    public async Task Read_SortsBySymbolThenExchange()
    {
        _store.Store(Okx, [Quote(Okx, "ETH-USDT"), Quote(Okx, "BTC-USDT")]);
        _store.Store(Binance, [Quote(Binance, "BTC-USDT")]);

        var views = await ReadAsync();

        Assert.Equal(["BTC-USDT Binance", "BTC-USDT OKX", "ETH-USDT OKX"],
            views.Select(view => $"{view.Symbol.Value} {view.Exchange.Value}"));
    }

    [Fact]
    public async Task Read_SkipsStaleQuotes()
    {
        _store.Store(Binance, [Quote(Binance, "BTC-USDT", observed: Now.AddMinutes(-5).AddSeconds(-1))]);

        Assert.Empty(await ReadAsync());
    }

    [Fact]
    public async Task MissingPair_StaysUntilItGoesStale()
    {
        // One response without the pair does not hide it; a pair gone for good expires with the cutoff.
        _store.Store(Binance, [Quote(Binance, "BTC-USDT"), Quote(Binance, "ETH-USDT")]);
        _clock.Advance(TimeSpan.FromMinutes(1));
        _store.Store(Binance, [Quote(Binance, "BTC-USDT", observed: _clock.GetUtcNow())]);
        Assert.Equal(2, (await ReadAsync()).Count);

        _clock.Advance(TimeSpan.FromMinutes(4).Add(TimeSpan.FromSeconds(1)));

        Assert.Equal("BTC-USDT", Assert.Single(await ReadAsync()).Symbol.Value);
    }

    [Fact]
    public async Task MissingPair_NoLongerTrading_IsRemovedAtOnce()
    {
        // The price of a stopped contract is frozen and gives a false spread; ETH is only missing from one answer.
        _store.Store(Binance, [Quote(Binance, "BTC-USDT"), Quote(Binance, "ETH-USDT"), Quote(Binance, "EWY-USDT")]);
        _store.Store(Okx, [Quote(Okx, "EWY-USDT")]);

        _store.Store(Binance, [Quote(Binance, "BTC-USDT")],
            new HashSet<Symbol> { Symbol.Create("BTC-USDT"), Symbol.Create("ETH-USDT") });

        Assert.Equal(["BTC-USDT Binance", "ETH-USDT Binance", "EWY-USDT OKX"],
            (await ReadAsync()).Select(view => $"{view.Symbol.Value} {view.Exchange.Value}"));
    }

    [Fact]
    public async Task ReceivedQuote_NotInTheTradingListYet_IsKept()
    {
        // A contract listed after the last read of the instrument list.
        _store.Store(Binance, [Quote(Binance, "NEW-USDT")], new HashSet<Symbol> { Symbol.Create("BTC-USDT") });

        Assert.Equal("NEW-USDT", Assert.Single(await ReadAsync()).Symbol.Value);
    }

    [Fact]
    public async Task NewSnapshot_ReplacesTheQuoteAndKeepsOtherExchanges()
    {
        _store.Store(Okx, [Quote(Okx, "BTC-USDT")]);
        _store.Store(Binance, [Quote(Binance, "BTC-USDT", rate: 0.0001m)]);
        _store.Store(Binance, [Quote(Binance, "BTC-USDT", rate: 0.0002m) with { BidPrice = null }]);

        var views = await ReadAsync();

        var binance = Assert.Single(views, view => view.Exchange == Binance);
        Assert.Equal(0.0002m, binance.FundingRate);
        Assert.Null(binance.BidPrice);
        Assert.Single(views, view => view.Exchange == Okx);
    }

    [Fact]
    public async Task Snapshot_IgnoresQuotesOfAnotherExchange()
    {
        _store.Store(Binance, [Quote(Okx, "BTC-USDT")]);

        Assert.Empty(await ReadAsync());
    }

    private Task<IReadOnlyList<CurrentMarketDataView>> ReadAsync() =>
        _reader.GetCurrentMarketDataAsync(TestContext.Current.CancellationToken);

    private static CurrentRateSnapshot Quote(
        ExchangeId exchange,
        string symbol,
        decimal? rate = 0.0001m,
        int? interval = 8,
        DateTimeOffset? observed = null) => new(
        exchange,
        Symbol.Create(symbol),
        MarkPrice: 100m,
        FundingRate: rate,
        FundingIntervalHours: interval,
        NextFundingTime: Now.AddHours(4),
        ObservedOnUtc: observed ?? Now,
        BidPrice: 99m,
        AskPrice: 101m);
}
