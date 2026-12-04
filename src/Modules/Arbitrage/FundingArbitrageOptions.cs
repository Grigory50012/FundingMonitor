namespace FundingMonitor.Arbitrage;

internal sealed class FundingArbitrageOptions
{
    public const string SectionName = "FundingArbitrage";

    public int MaxRateAgeMinutes { get; init; } = 5;
}
