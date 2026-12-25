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
    /// <summary>
    /// Stores the exchange's quotes and returns how many there are; 0 when the poll failed. An answer without
    /// quotes is a failure too: storing it would look like the exchange had been working.
    /// </summary>
    public async Task<int> CollectAsync(ExchangeId exchange, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var response = await exchangeMarketData.GetCurrentRatesAsync(exchange, cancellationToken);
        if (!response.IsSuccess || response.Value is null)
        {
            logger.LogDebug("[{Exchange}] Current-rate collection failed: {ErrorCode}",
                exchange.Value, response.Error?.Code);
            return 0;
        }
        if (response.Value.Count == 0)
        {
            logger.LogWarning("[{Exchange}] The exchange returned no usable rates", exchange.Value);
            return 0;
        }

        store.Store(exchange, response.Value);
        logger.LogDebug(
            "[{Exchange}] Current-rate cycle completed: {Rates} rates in {DurationMs} ms",
            exchange.Value, response.Value.Count,
            Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        return response.Value.Count;
    }
}
