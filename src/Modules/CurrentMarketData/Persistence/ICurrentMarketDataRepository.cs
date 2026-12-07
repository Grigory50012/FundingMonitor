using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.CurrentMarketData.Persistence;

internal interface ICurrentMarketDataRepository
{
    /// <summary>
    /// Upserts the exchange snapshot, adds an Outbox event for every new pair or changed
    /// next funding time and deactivates missing stale pairs, all in one transaction.
    /// </summary>
    /// <returns>The number of Outbox events added.</returns>
    Task<int> StoreSnapshotAsync(
        ExchangeId exchange,
        IReadOnlyCollection<CurrentRateSnapshot> snapshots,
        CancellationToken cancellationToken);
}
