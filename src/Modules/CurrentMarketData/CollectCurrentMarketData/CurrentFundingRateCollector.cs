using System.Diagnostics;
using FundingMonitor.CurrentMarketData.Persistence;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.CurrentMarketData.CollectCurrentMarketData;

internal sealed class CurrentFundingRateCollector(
    IExchangeMarketDataModule exchangeMarketData,
    ICurrentMarketDataRepository repository,
    ILogger<CurrentFundingRateCollector> logger)
{
    public async Task CollectAsync(ExchangeId exchange, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var response = await exchangeMarketData.GetCurrentRatesAsync(exchange, cancellationToken);
        if (!response.IsSuccess || response.Value is null)
        {
            logger.LogDebug("[{Exchange}] Current-rate collection failed: {ErrorCode}",
                exchange.Value, response.Error?.Code);
            return;
        }

        var eventCount = await repository.StoreSnapshotAsync(exchange, response.Value, cancellationToken);
        logger.LogInformation(
            "[{Exchange}] Current-rate cycle completed: {Rates} rates, {Events} events in {DurationMs} ms",
            exchange.Value, response.Value.Count, eventCount,
            Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }
}
