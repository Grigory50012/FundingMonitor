using FundingMonitor.CurrentMarketData.Contracts;

namespace FundingMonitor.Arbitrage;

/// <summary>Reads the current quotes and returns the arbitrage snapshot computed from them.</summary>
internal sealed class ArbitrageQuotes(ICurrentMarketDataModule rates, ArbitrageSnapshotCache snapshots)
{
    internal async Task<ArbitrageSnapshot> GetSnapshotAsync(CancellationToken cancellationToken)
    {
        var current = await rates.GetCurrentMarketDataAsync(new CurrentMarketDataQuery(null, null), cancellationToken);
        return await snapshots.GetAsync(current, cancellationToken);
    }
}
