using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.HistoricalRates.CollectHistoricalRates;
using FundingMonitor.HistoricalRates.Persistence;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace FundingMonitor.HistoricalRates.UnitTests.CollectHistoricalRates;

public sealed class HistoricalRatesCollectorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
    private static readonly ExchangeId Okx = ExchangeId.Parse("OKX");
    private static readonly Symbol Btc = Symbol.Create("BTC-USDT");

    [Fact]
    public async Task CollectAsync_RequestsFullHistoryWindow()
    {
        // The full window is requested every time, so a gap anywhere in it is filled by the next collection.
        var market = new Market(Result<IReadOnlyList<HistoricalRatePoint>>.Success([]));

        var latest = await CollectAsync(market, new Store());

        Assert.Equal(new HistoricalRatesRequest(Okx, Btc, Now.AddDays(-31), Now), Assert.Single(market.Requests));
        Assert.Null(latest);
    }

    [Fact]
    public async Task CollectAsync_StoresEveryPointAndReturnsTheLatestPayment()
    {
        var latest = Now.AddHours(-4);
        var market = new Market(Result<IReadOnlyList<HistoricalRatePoint>>.Success(
        [
            new HistoricalRatePoint(Okx, Btc, 0.0002m, latest, Now),
            new HistoricalRatePoint(Okx, Btc, -0.1m, latest.AddHours(-8), Now) { IsSpecial = true }
        ]));
        var store = new Store();

        Assert.Equal(latest, await CollectAsync(market, store));
        Assert.Equal(
            [
                new HistoricalFundingRate(Okx, Btc, 0.0002m, latest, Now),
                new HistoricalFundingRate(Okx, Btc, -0.1m, latest.AddHours(-8), Now) { IsSpecial = true }
            ],
            Assert.Single(store.Writes));
    }

    [Fact]
    public async Task CollectAsync_ExchangeFailure_ThrowsItsErrorAndStoresNothing()
    {
        var error = new Error("Exchange.Timeout", "Too slow");
        var store = new Store();

        var thrown = await Assert.ThrowsAsync<HistoricalRatesCollector.ExchangeRequestException>(() =>
            CollectAsync(new Market(Result<IReadOnlyList<HistoricalRatePoint>>.Failure(error)), store));

        Assert.Equal(error, thrown.Error);
        Assert.Empty(store.Writes);
    }

    private static Task<DateTimeOffset?> CollectAsync(Market market, Store store) =>
        new HistoricalRatesCollector(market, store, new FakeTimeProvider(Now))
            .CollectAsync(Okx, Btc, TestContext.Current.CancellationToken);

    private sealed class Store : IHistoricalRatesRepository
    {
        public List<IReadOnlyCollection<HistoricalFundingRate>> Writes { get; } = [];

        public Task StoreHistoryAsync(IReadOnlyCollection<HistoricalFundingRate> rates, CancellationToken cancellationToken)
        {
            Writes.Add(rates);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<HistoricalFundingRate>> GetPaymentsAsync(
            PaymentsQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<LatestPayment>> GetLatestPaymentsAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class Market(Result<IReadOnlyList<HistoricalRatePoint>> history) : IExchangeMarketDataModule
    {
        public List<HistoricalRatesRequest> Requests { get; } = [];

        public Task<Result<IReadOnlyList<HistoricalRatePoint>>> GetHistoricalRatesAsync(
            HistoricalRatesRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(history);
        }

        public Task<Result<IReadOnlyList<CurrentRateSnapshot>>> GetCurrentRatesAsync(
            ExchangeId exchange, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
