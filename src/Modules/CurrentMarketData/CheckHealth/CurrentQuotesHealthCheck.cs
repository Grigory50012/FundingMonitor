using FundingMonitor.CurrentMarketData.CollectCurrentMarketData;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace FundingMonitor.CurrentMarketData.CheckHealth;

/// <summary>
/// Reports whether every supported exchange has fresh quotes. A missing exchange degrades the service:
/// the dashboard still works on the others. No fresh quotes at all, after some had arrived, is unhealthy.
/// </summary>
internal sealed class CurrentQuotesHealthCheck(
    CurrentMarketDataStore store,
    IOptions<CurrentDataCollectionOptions> options) : IHealthCheck
{
    public const string Name = "current-quotes";

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken)
    {
        var fresh = store.FreshExchanges();
        var missing = ExchangeId.Supported.Where(exchange => !fresh.Contains(exchange)).ToArray();
        if (missing.Length == 0)
            return Task.FromResult(HealthCheckResult.Healthy("Fresh quotes from every exchange."));
        if (!store.HasReceivedQuotes)
            return Task.FromResult(HealthCheckResult.Degraded("Waiting for the first quotes."));

        var minutes = options.Value.DeactivateMissingAfterMinutes;
        var names = string.Join(", ", missing.Select(exchange => exchange.Value));
        return Task.FromResult(fresh.Count == 0
            ? HealthCheckResult.Unhealthy($"No fresh quotes from any exchange for over {minutes} min.")
            : HealthCheckResult.Degraded($"No fresh quotes from {names} for over {minutes} min."));
    }
}
