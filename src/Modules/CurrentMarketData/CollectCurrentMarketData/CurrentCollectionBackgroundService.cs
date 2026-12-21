using FundingMonitor.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FundingMonitor.CurrentMarketData.CollectCurrentMarketData;

/// <summary>
/// Polls all exchanges on one shared tick so both legs of a pair come from the same moment.
/// An exchange whose previous poll is still running skips the tick instead of delaying the others.
/// </summary>
internal sealed class CurrentCollectionBackgroundService(
    IServiceScopeFactory scopeFactory,
    IOptions<CurrentDataCollectionOptions> options,
    ILogger<CurrentCollectionBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var polls = ExchangeId.Supported.ToDictionary(exchange => exchange, _ => Task.CompletedTask);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.UpdateIntervalSeconds));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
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
            }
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
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var collector = scope.ServiceProvider.GetRequiredService<CurrentFundingRateCollector>();
            await collector.CollectAsync(exchange, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "[{Exchange}] Current-rate collection cycle failed", exchange.Value);
        }
    }
}
