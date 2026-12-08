using System.Collections.Concurrent;
using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.HistoricalRates.CollectHistoricalRates;
using FundingMonitor.HistoricalRates.Persistence;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Xunit;
using static FundingMonitor.HistoricalRates.UnitTests.HistoryCollectionScheduleTests;

namespace FundingMonitor.HistoricalRates.UnitTests;

public sealed class HistoryCollectionBackgroundServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 16, 0, 30, TimeSpan.Zero);
    private static readonly DateTimeOffset LastPayment = new(2026, 12, 8, 16, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Pass_CollectsOnlyContractsMissingTheLatestPayment()
    {
        var current = Contract("BTC-USDT", next: LastPayment.AddHours(8));
        var behind = Contract("ETH-USDT", next: LastPayment.AddHours(8));
        var market = new Market();
        var store = new Store([new LatestPayment(current.Exchange, current.Symbol, LastPayment)]);

        await RunFirstPassAsync([current, behind], market, store, until: () => store.Writes.Count == 1);

        var request = Assert.Single(market.Requests);
        Assert.Equal(behind.Symbol, request.Symbol);
        Assert.Equal(LastPayment, Assert.Single(store.Writes.Single()).FundingTime);
    }

    [Fact]
    public async Task ExchangeWideError_PausesOnlyThatExchange()
    {
        var binance = new[] { Contract("BTC-USDT", next: LastPayment.AddHours(8)), Contract("ETH-USDT", next: LastPayment.AddHours(8)) };
        var okx = Contract("BTC-USDT", next: LastPayment.AddHours(8), exchange: ExchangeId.Parse("OKX"));
        var market = new Market { FailBinanceWith = "Exchange.GeoRestricted" };
        var store = new Store([]);

        var (schedule, _) = await RunFirstPassAsync([.. binance, okx], market, store, until: () => store.Writes.Count == 1);

        // Concurrency 1: the first Binance error stops the pass before the second contract.
        Assert.Single(market.Requests, request => request.Exchange == ExchangeId.Parse("Binance"));
        Assert.Equal(ExchangeId.Parse("OKX"), Assert.Single(store.Writes).Single().Exchange);
        Assert.Empty(schedule.SelectDue(ExchangeId.Parse("Binance"), binance));
    }

    [Fact]
    public async Task ContractError_DelaysOnlyThatContract()
    {
        var failing = Contract("BTC-USDT", next: LastPayment.AddHours(8));
        var other = Contract("ETH-USDT", next: LastPayment.AddHours(8));
        var market = new Market { FailBinanceWith = "Exchange.InvalidRequest", FailSymbol = failing.Symbol };
        var store = new Store([]);

        var (schedule, clock) = await RunFirstPassAsync([failing, other], market, store, until: () => store.Writes.Count == 1);

        Assert.Equal(2, market.Requests.Count);
        Assert.Equal(other.Symbol, Assert.Single(store.Writes).Single().Symbol);
        Assert.Empty(schedule.SelectDue(failing.Exchange, [failing, other]));
        clock.Advance(HistoryCollectionSchedule.FirstRetryDelay);
        Assert.Equal(failing, Assert.Single(schedule.SelectDue(failing.Exchange, [failing, other])));
    }

    private static async Task<(HistoryCollectionSchedule Schedule, FakeTimeProvider Clock)> RunFirstPassAsync(
        IReadOnlyList<CurrentMarketDataView> contracts,
        Market market,
        Store store,
        Func<bool> until)
    {
        var clock = new FakeTimeProvider(Now);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(clock);
        services.AddSingleton<IExchangeMarketDataModule>(market);
        services.AddSingleton<IHistoricalRatesRepository>(store);
        services.AddSingleton<ICurrentMarketDataModule>(new CurrentMarketData(contracts));
        services.AddSingleton(Options.Create(new HistoricalDataCollectionOptions { DefaultConcurrencyPerExchange = 1 }));
        services.AddScoped<HistoricalRatesCollector>();
        services.AddSingleton<HistoryCollectionSchedule>();
        services.AddSingleton<IHostedService, HistoryCollectionBackgroundService>();
        await using var provider = services.BuildServiceProvider();
        var service = provider.GetRequiredService<IHostedService>();
        var cancellationToken = TestContext.Current.CancellationToken;

        await service.StartAsync(cancellationToken);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!until() && DateTime.UtcNow < deadline)
            await Task.Delay(10, cancellationToken);
        // Stopping waits for the running passes, so no request is still in flight afterwards.
        await service.StopAsync(cancellationToken);
        Assert.True(until(), "the first pass did not finish");
        return (provider.GetRequiredService<HistoryCollectionSchedule>(), clock);
    }

    private sealed class CurrentMarketData(IReadOnlyList<CurrentMarketDataView> contracts) : ICurrentMarketDataModule
    {
        public Task<IReadOnlyList<CurrentMarketDataView>> GetCurrentMarketDataAsync(
            CurrentMarketDataQuery query, CancellationToken cancellationToken) => Task.FromResult(contracts);
    }

    private sealed class Store(IReadOnlyList<LatestPayment> latest) : IHistoricalRatesRepository
    {
        public ConcurrentQueue<IReadOnlyCollection<HistoricalFundingRate>> Writes { get; } = new();

        public Task<IReadOnlyList<LatestPayment>> GetLatestPaymentsAsync(CancellationToken cancellationToken) =>
            Task.FromResult(latest);

        public Task StoreHistoryAsync(IReadOnlyCollection<HistoricalFundingRate> rates, CancellationToken cancellationToken)
        {
            Writes.Enqueue(rates);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<HistoricalFundingRate>> GetPaymentsAsync(
            PaymentsQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class Market : IExchangeMarketDataModule
    {
        public string? FailBinanceWith { get; init; }
        public Symbol? FailSymbol { get; init; }
        public ConcurrentQueue<HistoricalRatesRequest> Requests { get; } = new();

        public Task<Result<IReadOnlyList<HistoricalRatePoint>>> GetHistoricalRatesAsync(
            HistoricalRatesRequest request, CancellationToken cancellationToken)
        {
            Requests.Enqueue(request);
            if (FailBinanceWith is { } code && request.Exchange == ExchangeId.Parse("Binance") &&
                (FailSymbol is null || FailSymbol == request.Symbol))
                return Task.FromResult(Result<IReadOnlyList<HistoricalRatePoint>>.Failure(
                    new Error(code, "Simulated failure", ErrorType.Unavailable)));
            return Task.FromResult(Result<IReadOnlyList<HistoricalRatePoint>>.Success(
                [new HistoricalRatePoint(request.Exchange, request.Symbol, 0.0001m, LastPayment, Now)]));
        }

        public Task<Result<IReadOnlyList<CurrentRateSnapshot>>> GetCurrentRatesAsync(
            ExchangeId exchange, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
