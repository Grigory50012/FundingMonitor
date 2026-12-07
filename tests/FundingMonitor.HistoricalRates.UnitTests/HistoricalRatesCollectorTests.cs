using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.HistoricalRates.CollectHistoricalRates;
using FundingMonitor.HistoricalRates.Persistence;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace FundingMonitor.HistoricalRates.UnitTests;

public sealed class HistoricalRatesCollectorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
    private static readonly ExchangeId Exchange = ExchangeId.Parse("Binance");
    private static readonly Symbol PairSymbol = Symbol.Create("BTC-USDT");

    [Fact]
    public async Task RepeatedEvent_CollectsHistoryAgain()
    {
        var (collector, market, store) = Create(lastFundingTime: null);

        await collector.CollectAsync(Exchange, PairSymbol, TestContext.Current.CancellationToken);
        await collector.CollectAsync(Exchange, PairSymbol, TestContext.Current.CancellationToken);

        Assert.Equal(2, market.Requests.Count);
        Assert.Equal(2, store.Writes);
    }

    [Fact]
    public async Task NewPair_RequestsFullHistoryWindow()
    {
        var (collector, market, _) = Create(lastFundingTime: null);

        await collector.CollectAsync(Exchange, PairSymbol, TestContext.Current.CancellationToken);

        var request = Assert.Single(market.Requests);
        Assert.Equal(Now.AddMonths(-1), request.From);
        Assert.Equal(Now, request.To);
    }

    [Fact]
    public async Task KnownPair_RequestsFromLastPaymentWithOverlap()
    {
        var lastFundingTime = Now.AddHours(-8);
        var (collector, market, _) = Create(lastFundingTime);

        await collector.CollectAsync(Exchange, PairSymbol, TestContext.Current.CancellationToken);

        var request = Assert.Single(market.Requests);
        Assert.Equal(lastFundingTime - HistoricalRatesCollector.Overlap, request.From);
        Assert.Equal(Now, request.To);
    }

    [Fact]
    public async Task StalePair_RequestIsClampedToHistoryWindow()
    {
        var (collector, market, _) = Create(lastFundingTime: Now.AddMonths(-3));

        await collector.CollectAsync(Exchange, PairSymbol, TestContext.Current.CancellationToken);

        Assert.Equal(Now.AddMonths(-1), Assert.Single(market.Requests).From);
    }

    private static (HistoricalRatesCollector Collector, Market Market, Store Store) Create(
        DateTimeOffset? lastFundingTime)
    {
        var market = new Market();
        var store = new Store(lastFundingTime);
        var collector = new HistoricalRatesCollector(market, store,
            Options.Create(new HistoricalDataCollectionOptions { MaxHistoryMonths = 1 }),
            new FakeTimeProvider(Now));
        return (collector, market, store);
    }

    private sealed class Store(DateTimeOffset? lastFundingTime) : IHistoricalRatesRepository
    {
        public int Writes { get; private set; }

        public Task<IReadOnlyList<HistoricalFundingRate>> GetPaymentsAsync(
            DateTimeOffset since, DateTimeOffset until, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<HistoricalFundingRate>> GetHistoryAsync(
            HistoricalRatesQuery query, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<DateTimeOffset?> GetLastFundingTimeAsync(
            ExchangeId exchange, Symbol symbol, CancellationToken cancellationToken) =>
            Task.FromResult(lastFundingTime);

        public Task StoreHistoryAsync(
            IReadOnlyCollection<HistoricalFundingRate> rates, CancellationToken cancellationToken)
        {
            Writes++;
            return Task.CompletedTask;
        }
    }

    private sealed class Market : IExchangeMarketDataModule
    {
        public List<HistoricalRatesRequest> Requests { get; } = [];

        public Task<Result<IReadOnlyList<HistoricalRatePoint>>> GetHistoricalRatesAsync(
            HistoricalRatesRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(Result<IReadOnlyList<HistoricalRatePoint>>.Success([]));
        }

        public Task<Result<IReadOnlyList<CurrentRateSnapshot>>> GetCurrentRatesAsync(
            ExchangeId exchange, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
