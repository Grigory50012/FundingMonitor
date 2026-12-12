using FundingMonitor.HistoricalRates.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FundingMonitor.HistoricalRates.CheckHealth;

/// <summary>Reports whether the history database answers; without it history is neither stored nor served.</summary>
internal sealed class HistoryDatabaseHealthCheck(HistoricalRatesDbContext dbContext) : IHealthCheck
{
    public const string Name = "history-database";

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken)
    {
        try
        {
            return await dbContext.Database.CanConnectAsync(cancellationToken)
                ? HealthCheckResult.Healthy("The history database answers.")
                : HealthCheckResult.Unhealthy("The history database does not answer.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return HealthCheckResult.Unhealthy("The history database does not answer.", exception);
        }
    }
}
