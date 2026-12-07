namespace FundingMonitor.Arbitrage.GetFundingArbitrage;

internal sealed class FundingArbitrageDetector(ArbitrageQuotes quotes)
{
    public async Task<IReadOnlyList<FundingArbitrageOpportunity>> DetectAsync(
        CancellationToken cancellationToken)
    {
        var (now, pairs) = await quotes.GetPairsAsync(cancellationToken);
        return pairs
            .Select(pair => FundingArbitrageOpportunity.TryCreate(pair, now))
            .OfType<FundingArbitrageOpportunity>()
            .ToArray();
    }
}
