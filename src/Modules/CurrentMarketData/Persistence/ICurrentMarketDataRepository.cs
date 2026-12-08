using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.CurrentMarketData.Persistence;

internal interface ICurrentMarketDataRepository
{
    /// <summary>
    /// Upserts the exchange snapshot and deactivates missing stale pairs in one SaveChanges.
    /// </summary>
    Task StoreSnapshotAsync(
        ExchangeId exchange,
        IReadOnlyCollection<CurrentRateSnapshot> snapshots,
        CancellationToken cancellationToken);
}
