using System.Collections.Concurrent;
using FundingMonitor.CurrentMarketData.CollectCurrentMarketData;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FundingMonitor.CurrentMarketData.UnitTests.CollectCurrentMarketData;

public sealed class CurrentCollectionBackgroundServiceTests
{
    [Fact]
    public async Task FirstPoll_StartsWithoutWaitingForTheInterval()
    {
        var log = await RunAsync(intervalSeconds: 3600, failBinancePolls: 0, untilBinancePoll: 1);

        Assert.Contains(log, message => message.StartsWith("[Binance] First quotes received"));
    }

    [Fact]
    public async Task Information_TellsAboutRecoveryOnce_NotAboutEveryPoll()
    {
        var log = await RunAsync(intervalSeconds: 1, failBinancePolls: 1, untilBinancePoll: 3);

        Assert.StartsWith("[Binance] Quotes recovered after 1 failed polls",
            Assert.Single(log, message => message.Contains("[Binance]")));
        Assert.Single(log, message => message.Contains("[OKX]"));
    }

    /// <summary>Runs the service until the given Binance poll has finished; returns its Information messages.</summary>
    private static async Task<IReadOnlyCollection<string>> RunAsync(int intervalSeconds, int failBinancePolls, int untilBinancePoll)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var options = Options.Create(new CurrentDataCollectionOptions { UpdateIntervalSeconds = intervalSeconds });
        var market = new Market(failBinancePolls, untilBinancePoll);
        await using var provider = new ServiceCollection()
            .AddSingleton<IExchangeMarketDataModule>(market)
            .AddSingleton(new CurrentMarketDataStore(TimeProvider.System, options))
            .AddSingleton<ILogger<CurrentFundingRateCollector>>(NullLogger<CurrentFundingRateCollector>.Instance)
            .AddScoped<CurrentFundingRateCollector>()
            .BuildServiceProvider();
        var logger = new InformationLog();
        using var service = new CurrentCollectionBackgroundService(
            provider.GetRequiredService<IServiceScopeFactory>(), options, logger);

        await service.StartAsync(timeout.Token);
        await market.Reached.Task.WaitAsync(timeout.Token);
        // Stopping waits for the running polls, so the last one is logged too.
        await service.StopAsync(timeout.Token);
        return logger.Messages;
    }

    private sealed class Market(int failBinancePolls, int untilBinancePoll) : IExchangeMarketDataModule
    {
        private int _binancePolls;
        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<Result<IReadOnlyList<CurrentRateSnapshot>>> GetCurrentRatesAsync(
            ExchangeId exchange, CancellationToken cancellationToken)
        {
            if (exchange == ExchangeId.Parse("Binance"))
            {
                var poll = ++_binancePolls;
                if (poll == untilBinancePoll)
                    Reached.TrySetResult();
                if (poll <= failBinancePolls)
                    return Task.FromResult(Result<IReadOnlyList<CurrentRateSnapshot>>.Failure(new Error("Exchange.Network", "Down")));
            }
            return Task.FromResult(Result<IReadOnlyList<CurrentRateSnapshot>>.Success(
            [
                new CurrentRateSnapshot(exchange, Symbol.Create("BTC-USDT"), 100m, 0.0001m, 8, null, DateTimeOffset.UtcNow)
            ]));
        }

        public Task<Result<IReadOnlyList<HistoricalRatePoint>>> GetHistoricalRatesAsync(
            HistoricalRatesRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class InformationLog : ILogger<CurrentCollectionBackgroundService>
    {
        public ConcurrentQueue<string> Messages { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Information)
                Messages.Enqueue(formatter(state, exception));
        }
    }
}
