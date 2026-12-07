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
    [Fact]
    public async Task RepeatedEvent_CollectsHistoryAgain()
    {
        var market = new Market();
        var store = new Store();
        var collector = new HistoricalRatesCollector(market, store,
            Options.Create(new HistoricalDataCollectionOptions()), TimeProvider.System);
        var exchange = ExchangeId.Parse("Binance");
        var symbol = Symbol.Create("BTC-USDT");
        var cancellationToken = TestContext.Current.CancellationToken;

        await collector.CollectAsync(exchange, symbol, cancellationToken);
        await collector.CollectAsync(exchange, symbol, cancellationToken);

        Assert.Equal(2, market.Calls);
        Assert.Equal(2, store.Writes);
    }

    [Fact]
    public async Task CollectAsync_RequestsFullHistoryWindow()
    {
        // The full window is requested every time, so a gap anywhere in it is filled by the next event.
        var now = new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
        var market = new Market();
        var collector = new HistoricalRatesCollector(market, new Store(),
            Options.Create(new HistoricalDataCollectionOptions { MaxHistoryMonths = 1 }), new FakeTimeProvider(now));

        await collector.CollectAsync(ExchangeId.Parse("OKX"), Symbol.Create("BTC-USDT"),
            TestContext.Current.CancellationToken);

        var request = Assert.Single(market.Requests);
        Assert.Equal(now.AddMonths(-1), request.From);
        Assert.Equal(now, request.To);
    }

    private sealed class Store : IHistoricalRatesRepository
    {
        public Task<IReadOnlyList<HistoricalFundingRate>> GetPaymentsAsync(
            DateTimeOffset since, DateTimeOffset until, CancellationToken cancellationToken) => throw new NotSupportedException();

        public int Writes { get; private set; }
        public Task<IReadOnlyList<HistoricalFundingRate>> GetHistoryAsync(
            HistoricalRatesQuery query,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task StoreHistoryAsync(IReadOnlyCollection<HistoricalFundingRate> rates, CancellationToken cancellationToken)
        {
            Writes++;
            return Task.CompletedTask;
        }
    }

    private sealed class Market : IExchangeMarketDataModule
    {
        public List<HistoricalRatesRequest> Requests { get; } = [];
        public int Calls => Requests.Count;
        public Task<Result<IReadOnlyList<HistoricalRatePoint>>> GetHistoricalRatesAsync(HistoricalRatesRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(Result<IReadOnlyList<HistoricalRatePoint>>.Success([]));
        }
        public Task<Result<IReadOnlyList<CurrentRateSnapshot>>> GetCurrentRatesAsync(ExchangeId exchange, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
