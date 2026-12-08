using System.Diagnostics;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.CurrentMarketData.CollectCurrentMarketData;

internal sealed class CurrentFundingRateCollector(
    IExchangeMarketDataModule exchangeMarketData,
    CurrentMarketDataStore store,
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

        store.Store(exchange, response.Value);
        logger.LogInformation(
            "[{Exchange}] Current-rate cycle completed: {Rates} rates in {DurationMs} ms",
            exchange.Value, response.Value.Count,
            Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }
}
