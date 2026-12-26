using Microsoft.Extensions.Hosting;

namespace FundingMonitor.Arbitrage.FundingHistory;

/// <summary>Loads funding history at start and then checks it for changes once a minute, outside of requests.</summary>
internal sealed class FundingHistoryRefreshService(FundingHistoryCache cache, TimeProvider timeProvider)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(FundingHistoryCache.ReloadInterval, timeProvider);
        try
        {
            do
            {
                await cache.ReloadAsync(stoppingToken);
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
