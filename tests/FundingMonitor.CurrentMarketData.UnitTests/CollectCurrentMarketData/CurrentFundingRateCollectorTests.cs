using FundingMonitor.CurrentMarketData.CollectCurrentMarketData;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FundingMonitor.CurrentMarketData.UnitTests.CollectCurrentMarketData;

public sealed class CurrentFundingRateCollectorTests
{
    [Fact]
    public async Task HostedCollection_SavesAndPollsBinanceAgainWhileOkxWaits()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        var store = CreateStore();
        var marketData = new StubMarketDataModule(holdOkx: true, () => Stored(store, "Binance"));
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IExchangeMarketDataModule>(marketData);
        services.AddSingleton(store);
        services.AddScoped<CurrentFundingRateCollector>();
        await using var provider = services.BuildServiceProvider();
        using var background = new CurrentCollectionBackgroundService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new CurrentDataCollectionOptions { UpdateIntervalSeconds = 1 }),
            NullLogger<CurrentCollectionBackgroundService>.Instance);

        await background.StartAsync(timeout.Token);
        try
        {
            await marketData.OkxWaiting.Task.WaitAsync(timeout.Token);
            Assert.True(await marketData.SecondBinancePoll.Task.WaitAsync(timeout.Token),
                "Binance must store its first snapshot before fetching the second.");
            Assert.False(Stored(store, "OKX"));
        }
        finally
        {
            await background.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task CollectAsync_ExchangeRequestFails_StoresNothing()
    {
        var store = CreateStore();
        var collector = new CurrentFundingRateCollector(
            new StubMarketDataModule(),
            store,
            NullLogger<CurrentFundingRateCollector>.Instance);

        await collector.CollectAsync(ExchangeId.Parse("Bybit"), TestContext.Current.CancellationToken);

        Assert.Empty(store.GetFresh());
    }

    [Fact]
    public async Task CollectAsync_Success_StoresSnapshot()
    {
        var store = CreateStore();
        var collector = new CurrentFundingRateCollector(
            new StubMarketDataModule(),
            store,
            NullLogger<CurrentFundingRateCollector>.Instance);

        await collector.CollectAsync(ExchangeId.Parse("OKX"), TestContext.Current.CancellationToken);

        Assert.True(Stored(store, "OKX"));
    }

    [Fact]
    public async Task CollectAsync_StoppedContract_RemovesItsQuote()
    {
        var store = CreateStore();
        var okx = ExchangeId.Parse("OKX");
        store.Store(okx, [new(okx, Symbol.Create("EWY-USDT"), 100m, 0.0001m, 8, null, DateTimeOffset.UtcNow)]);
        var collector = new CurrentFundingRateCollector(
            new StubMarketDataModule { Trading = new HashSet<Symbol> { Symbol.Create("BTC-USDT") } },
            store,
            NullLogger<CurrentFundingRateCollector>.Instance);

        await collector.CollectAsync(okx, TestContext.Current.CancellationToken);

        Assert.Equal("BTC-USDT", Assert.Single(store.GetFresh()).Symbol.Value);
    }

    [Fact]
    public async Task CollectAsync_NoRates_CountsAsFailureAndStoresNothing()
    {
        var store = CreateStore();
        var collector = new CurrentFundingRateCollector(
            new StubMarketDataModule { Empty = true }, store, NullLogger<CurrentFundingRateCollector>.Instance);

        Assert.Equal(0, await collector.CollectAsync(ExchangeId.Parse("OKX"), TestContext.Current.CancellationToken));

        Assert.False(store.HasReceivedQuotes);
    }

    private static CurrentMarketDataStore CreateStore() =>
        new(TimeProvider.System, Options.Create(new CurrentDataCollectionOptions()));

    private static bool Stored(CurrentMarketDataStore store, string exchange) =>
        store.GetFresh().Any(quote => quote.Exchange == ExchangeId.Parse(exchange));

    private sealed class StubMarketDataModule(bool holdOkx = false, Func<bool>? binanceStored = null) : IExchangeMarketDataModule
    {
        private int _binancePolls;
        public bool Empty { get; init; }
        public IReadOnlySet<Symbol>? Trading { get; init; }
        public TaskCompletionSource OkxWaiting { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> SecondBinancePoll { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<Result<CurrentRates>> GetCurrentRatesAsync(
            ExchangeId exchange,
            CancellationToken cancellationToken)
        {
            if (holdOkx && exchange == ExchangeId.Parse("OKX"))
            {
                OkxWaiting.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }

            if (exchange == ExchangeId.Parse("Binance") && Interlocked.Increment(ref _binancePolls) == 2)
                SecondBinancePoll.TrySetResult(binanceStored?.Invoke() == true);

            if (exchange == ExchangeId.Parse("Bybit"))
                return Result<CurrentRates>.Failure(
                    new Error("Exchange.Timeout", "Exchange request timed out."));

            if (Empty)
                return Result<CurrentRates>.Success(new CurrentRates([]));

            IReadOnlyList<CurrentRateSnapshot> result =
            [
                new(
                    exchange,
                    Symbol.Create("BTC-USDT"),
                    100m,
                    0.0001m,
                    8,
                    DateTimeOffset.UtcNow.AddHours(8),
                    DateTimeOffset.UtcNow)
            ];
            return Result<CurrentRates>.Success(new CurrentRates(result, Trading));
        }

        public Task<Result<IReadOnlyList<HistoricalRatePoint>>> GetHistoricalRatesAsync(
            HistoricalRatesRequest request,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
