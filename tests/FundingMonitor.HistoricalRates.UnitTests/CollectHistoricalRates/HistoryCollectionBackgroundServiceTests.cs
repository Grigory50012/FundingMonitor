using System.Collections.Concurrent;
using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.HistoricalRates.CollectHistoricalRates;
using FundingMonitor.HistoricalRates.Persistence;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Xunit;
using static FundingMonitor.HistoricalRates.UnitTests.TestData.Contracts;

namespace FundingMonitor.HistoricalRates.UnitTests.CollectHistoricalRates;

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

        // The second contract confirms the error is exchange-wide, so Binance is paused.
        Assert.Equal(2, market.Requests.Count(request => request.Exchange == ExchangeId.Parse("Binance")));
        Assert.Equal(ExchangeId.Parse("OKX"), Assert.Single(store.Writes).Single().Exchange);
        Assert.Empty(schedule.SelectDue(ExchangeId.Parse("Binance"), binance));
    }

    [Fact]
    public async Task ExchangeWideErrorOfOneContract_DelaysOnlyThatContract()
    {
        var failing = Contract("BTC-USDT", next: LastPayment.AddHours(8));
        var other = Contract("ETH-USDT", next: LastPayment.AddHours(8));
        var market = new Market { FailBinanceWith = "Exchange.AccessDenied", FailSymbol = failing.Symbol };
        var store = new Store([]);

        var (schedule, clock) = await RunFirstPassAsync([failing, other], market, store, until: () => store.Writes.Count == 1);

        // One contract alone does not prove the exchange is blocked: the rest are still collected.
        Assert.Equal(other.Symbol, Assert.Single(store.Writes).Single().Symbol);
        Assert.Empty(schedule.SelectDue(failing.Exchange, [failing, other]));
        clock.Advance(HistoryCollectionSchedule.FirstRetryDelay);
        Assert.Equal(failing, Assert.Single(schedule.SelectDue(failing.Exchange, [failing, other])));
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

    [Theory]
    [InlineData("Exchange.AccessDenied")]
    [InlineData("Exchange.InvalidRequest")]
    public async Task ContractFailingForOverAnHour_IsAWarning(string errorCode)
    {
        var failing = Contract("BTC-USDT", next: LastPayment.AddHours(8));
        var other = Contract("ETH-USDT", next: LastPayment.AddHours(8));
        var market = new Market { FailBinanceWith = errorCode, FailSymbol = failing.Symbol };
        var store = new Store([]);
        var logger = new LevelLogger();

        await RunFirstPassAsync([failing, other], market, store, until: () => store.Writes.Count == 1, logger: logger,
            prepare: (schedule, clock) =>
            {
                while (schedule.RecordFailure(failing) < HistoryCollectionSchedule.MaxRetryDelay) { }
                clock.Advance(HistoryCollectionSchedule.MaxRetryDelay);
            });

        Assert.Contains("BTC-USDT", Assert.Single(logger.Warnings));
    }

    [Fact]
    public async Task BulkAnswer_ClosesCompleteContracts_AndTheRestIsReadWhole()
    {
        var complete = Contract("BTC-USDT", next: LastPayment.AddHours(8));
        var unknown = Contract("ETH-USDT", next: LastPayment.AddHours(8));
        var market = new Market { BulkSymbols = [complete.Symbol, unknown.Symbol, Symbol.Create("GONE-USDT")] };
        var store = new Store([]);

        await RunFirstPassAsync([complete, unknown], market, store, until: () => store.Writes.Count == 2,
            prepare: (schedule, _) => schedule.RecordSuccess(
                complete with { NextFundingTime = LastPayment }, LastPayment.AddHours(-8)));

        // Both payments are stored at once, without contracts nobody asked for; only the new contract is read whole.
        Assert.Equal([complete.Symbol, unknown.Symbol], store.Writes.First().Select(rate => rate.Symbol));
        Assert.Equal(unknown.Symbol, Assert.Single(market.Requests).Symbol);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BulkFailure_ContractsAreReadOneByOne(bool throws)
    {
        var contracts = new[] { Contract("BTC-USDT", next: LastPayment.AddHours(8)), Contract("ETH-USDT", next: LastPayment.AddHours(8)) };
        var market = new Market { BulkSymbols = [], BulkFails = !throws, BulkThrows = throws };
        var store = new Store([]);

        await RunFirstPassAsync(contracts, market, store, until: () => store.Writes.Count == 2);

        Assert.Equal(2, market.Requests.Count);
    }

    [Fact]
    public async Task FailedStart_IsRetriedAtTheNextCheck()
    {
        var contract = Contract("BTC-USDT", next: LastPayment.AddHours(8));
        var store = new Store([]) { FailReadsLeft = 1 };

        // The first check cannot read the stored history; the next one, a PassInterval later, collects.
        await RunFirstPassAsync([contract], new Market(), store, until: () => store.Writes.Count == 1,
            advanceAfterStart: HistoryCollectionBackgroundService.PassInterval);

        Assert.Equal(contract.Symbol, Assert.Single(store.Writes).Single().Symbol);
    }

    private static async Task<(HistoryCollectionSchedule Schedule, FakeTimeProvider Clock)> RunFirstPassAsync(
        IReadOnlyList<CurrentMarketDataView> contracts,
        Market market,
        Store store,
        Func<bool> until,
        TimeSpan? advanceAfterStart = null,
        LevelLogger? logger = null,
        Action<HistoryCollectionSchedule, FakeTimeProvider>? prepare = null)
    {
        var clock = new FakeTimeProvider(Now);
        var services = new ServiceCollection();
        services.AddLogging();
        if (logger is not null)
            services.AddSingleton<ILogger<HistoryCollectionBackgroundService>>(logger);
        services.AddSingleton<TimeProvider>(clock);
        services.AddSingleton<IExchangeMarketDataModule>(market);
        services.AddSingleton<IExchangeBulkHistoryModule>(market);
        services.AddSingleton<IHistoricalRatesRepository>(store);
        services.AddSingleton<ICurrentMarketDataModule>(new CurrentMarketData(contracts));
        services.AddSingleton(Options.Create(new HistoricalDataCollectionOptions { DefaultConcurrencyPerExchange = 1 }));
        services.AddScoped<HistoricalRatesCollector>();
        services.AddScoped<BulkPaymentsCollector>();
        services.AddSingleton<HistoryCollectionSchedule>();
        services.AddSingleton<IHostedService, HistoryCollectionBackgroundService>();
        await using var provider = services.BuildServiceProvider();
        prepare?.Invoke(provider.GetRequiredService<HistoryCollectionSchedule>(), clock);
        var service = provider.GetRequiredService<IHostedService>();
        var cancellationToken = TestContext.Current.CancellationToken;

        await service.StartAsync(cancellationToken);
        if (advanceAfterStart is { } advance)
        {
            var started = DateTime.UtcNow.AddSeconds(5);
            while (store.ReadAttempts == 0 && DateTime.UtcNow < started)
                await Task.Delay(10, cancellationToken);
            clock.Advance(advance);
        }
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!until() && DateTime.UtcNow < deadline)
            await Task.Delay(10, cancellationToken);
        // Stopping waits for the running passes, so no request is still in flight afterwards.
        await service.StopAsync(cancellationToken);
        Assert.True(until(), "the first pass did not finish");
        return (provider.GetRequiredService<HistoryCollectionSchedule>(), clock);
    }

    private sealed class LevelLogger : ILogger<HistoryCollectionBackgroundService>
    {
        public ConcurrentQueue<string> Warnings { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
                Warnings.Enqueue(formatter(state, exception));
        }
    }

    private sealed class CurrentMarketData(IReadOnlyList<CurrentMarketDataView> contracts) : ICurrentMarketDataModule
    {
        public Task<IReadOnlyList<CurrentMarketDataView>> GetCurrentMarketDataAsync(CancellationToken cancellationToken) =>
            Task.FromResult(contracts);
    }

    private sealed class Store(IReadOnlyList<LatestPayment> latest) : IHistoricalRatesRepository
    {
        public ConcurrentQueue<IReadOnlyCollection<HistoricalFundingRate>> Writes { get; } = new();

        public int FailReadsLeft { get; set; }
        public int ReadAttempts => _readAttempts;
        private int _readAttempts;

        public Task<IReadOnlyList<LatestPayment>> GetLatestPaymentsAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _readAttempts);
            if (FailReadsLeft-- > 0)
                return Task.FromException<IReadOnlyList<LatestPayment>>(new InvalidOperationException("Database is down"));
            return Task.FromResult(latest);
        }

        public Task StoreHistoryAsync(IReadOnlyCollection<HistoricalFundingRate> rates, CancellationToken cancellationToken)
        {
            Writes.Enqueue(rates);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<HistoricalFundingRate>> GetPaymentsAsync(
            PaymentsQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class Market : IExchangeMarketDataModule, IExchangeBulkHistoryModule
    {
        /// <summary>Contracts in the answer of the request for all of them; null when the exchange has none.</summary>
        public IReadOnlyList<Symbol>? BulkSymbols { get; init; }
        public bool BulkFails { get; init; }
        public bool BulkThrows { get; init; }

        public Task<Result<IReadOnlyList<HistoricalRatePoint>>?> GetAllHistoricalRatesAsync(
            ExchangeId exchange, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        {
            if (BulkThrows)
                throw new InvalidOperationException("Simulated failure");
            if (BulkFails)
                return Task.FromResult<Result<IReadOnlyList<HistoricalRatePoint>>?>(
                    Result<IReadOnlyList<HistoricalRatePoint>>.Failure(new Error("Exchange.Timeout", "Simulated failure")));
            return Task.FromResult(BulkSymbols is null ? null : Result<IReadOnlyList<HistoricalRatePoint>>.Success(
                BulkSymbols.Select(symbol => new HistoricalRatePoint(exchange, symbol, 0.0001m, LastPayment, Now)).ToArray()));
        }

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
                    new Error(code, "Simulated failure")));
            return Task.FromResult(Result<IReadOnlyList<HistoricalRatePoint>>.Success(
                [new HistoricalRatePoint(request.Exchange, request.Symbol, 0.0001m, LastPayment, Now)]));
        }

        public Task<Result<IReadOnlyList<CurrentRateSnapshot>>> GetCurrentRatesAsync(
            ExchangeId exchange, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
