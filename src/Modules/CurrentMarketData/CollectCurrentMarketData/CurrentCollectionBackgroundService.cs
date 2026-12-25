using System.Diagnostics;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FundingMonitor.CurrentMarketData.CollectCurrentMarketData;

/// <summary>
/// Polls all exchanges on one shared tick so both legs of a pair come from the same moment.
/// An exchange whose previous poll is still running skips the tick instead of delaying the others.
/// An ordinary poll is logged as Debug (there are 86 thousand a day); Information tells only about changes:
/// the first quotes, the recovery after failures and a poll slower than the interval.
/// </summary>
internal sealed class CurrentCollectionBackgroundService(
    IServiceScopeFactory scopeFactory,
    IOptions<CurrentDataCollectionOptions> options,
    ILogger<CurrentCollectionBackgroundService> logger) : BackgroundService
{
    private readonly TimeSpan _interval = TimeSpan.FromSeconds(options.Value.UpdateIntervalSeconds);
    private readonly Dictionary<ExchangeId, PollState> _states =
        ExchangeId.Supported.ToDictionary(exchange => exchange, _ => new PollState());

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var polls = ExchangeId.Supported.ToDictionary(exchange => exchange, _ => Task.CompletedTask);
        using var timer = new PeriodicTimer(_interval);
        try
        {
            do
            {
                var cycleId = Guid.NewGuid().ToString("N");
                foreach (var exchange in ExchangeId.Supported)
                {
                    if (!polls[exchange].IsCompleted)
                    {
                        logger.LogDebug("[{Exchange}] Previous poll still running, tick skipped", exchange.Value);
                        continue;
                    }
                    polls[exchange] = PollAsync(exchange, cycleId, stoppingToken);
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        await Task.WhenAll(polls.Values);
    }

    private async Task PollAsync(ExchangeId exchange, string cycleId, CancellationToken stoppingToken)
    {
        using var logScope = logger.BeginScope(new Dictionary<string, object?>
        {
            ["CycleId"] = cycleId,
            ["Exchange"] = exchange.Value
        });
        var started = Stopwatch.GetTimestamp();
        var rates = 0;
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var collector = scope.ServiceProvider.GetRequiredService<CurrentFundingRateCollector>();
            rates = await collector.CollectAsync(exchange, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "[{Exchange}] Current-rate collection cycle failed", exchange.Value);
        }
        LogChange(exchange, rates, started);
    }

    /// <summary>Failures themselves are already logged with their reason by the exchange gateway.</summary>
    private void LogChange(ExchangeId exchange, int rates, long pollStarted)
    {
        var state = _states[exchange];
        if (rates == 0)
        {
            if (state.FailedPolls++ == 0)
                state.FailingSince = pollStarted;
            return;
        }

        if (state.FailedPolls > 0)
            logger.LogInformation(
                "[{Exchange}] Quotes recovered after {FailedPolls} failed polls in {OutageSeconds:F0} s: {Rates} rates",
                exchange.Value, state.FailedPolls, Stopwatch.GetElapsedTime(state.FailingSince).TotalSeconds, rates);
        else if (!state.HasQuotes)
            logger.LogInformation("[{Exchange}] First quotes received: {Rates} rates", exchange.Value, rates);
        state.HasQuotes = true;
        state.FailedPolls = 0;

        var duration = Stopwatch.GetElapsedTime(pollStarted);
        if (duration > _interval)
            logger.LogInformation(
                "[{Exchange}] Slow poll: {DurationMs:F0} ms, longer than the interval of {IntervalMs:F0} ms",
                exchange.Value, duration.TotalMilliseconds, _interval.TotalMilliseconds);
    }

    /// <summary>Changed only by the exchange's own poll, and polls of one exchange never overlap.</summary>
    private sealed class PollState
    {
        public bool HasQuotes { get; set; }
        public int FailedPolls { get; set; }
        public long FailingSince { get; set; }
    }
}
