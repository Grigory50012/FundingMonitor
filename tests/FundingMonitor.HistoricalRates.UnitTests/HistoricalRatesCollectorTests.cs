using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.HistoricalRates.CollectHistoricalRates;
using FundingMonitor.HistoricalRates.Persistence;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Options;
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
        public int Calls { get; private set; }
        public Task<Result<IReadOnlyList<HistoricalRatePoint>>> GetHistoricalRatesAsync(HistoricalRatesRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(Result<IReadOnlyList<HistoricalRatePoint>>.Success([]));
        }
        public Task<Result<IReadOnlyList<CurrentRateSnapshot>>> GetCurrentRatesAsync(ExchangeId exchange, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
