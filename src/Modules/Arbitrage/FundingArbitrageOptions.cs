namespace FundingMonitor.Arbitrage;

internal sealed class FundingArbitrageOptions
{
    public const string SectionName = "FundingArbitrage";

    public int MaxRateAgeMinutes { get; init; } = 5;

    /// <summary>
    /// Largest ratio of the two legs' prices per coin. Quotes of one coin differ by well under 5%;
    /// a larger gap means the exchanges list different assets under one name (a crypto token on one,
    /// a stock on the other) or quote a different unit, so such legs never form a pair.
    /// </summary>
    public decimal MaxPriceRatio { get; init; } = 1.5m;
}
