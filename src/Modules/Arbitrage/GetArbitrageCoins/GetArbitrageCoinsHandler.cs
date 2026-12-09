namespace FundingMonitor.Arbitrage.GetArbitrageCoins;

/// <summary>
/// Coins that form at least one pair right now, under their common names (PEPE-USDT, not 1000PEPE-USDT):
/// the coin filter of the arbitrage tables offers only what they can show.
/// </summary>
public sealed class GetArbitrageCoinsHandler
{
    private readonly ArbitrageQuotes _quotes;

    internal GetArbitrageCoinsHandler(ArbitrageQuotes quotes) => _quotes = quotes;

    internal async Task<IReadOnlyList<string>> HandleAsync(CancellationToken cancellationToken) =>
        (await _quotes.GetSnapshotAsync(cancellationToken)).Coins;
}
