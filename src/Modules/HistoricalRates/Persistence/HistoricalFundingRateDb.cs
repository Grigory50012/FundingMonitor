namespace FundingMonitor.HistoricalRates.Persistence;

internal sealed class HistoricalFundingRateDb
{
    public required string Exchange { get; set; }
    public required string NormalizedSymbol { get; set; }
    public decimal FundingRate { get; set; }
    public DateTimeOffset FundingTime { get; set; }
    public DateTimeOffset CollectedOnUtc { get; set; }
    /// <summary>A one-off rate for a corporate event of the underlying asset, not regular funding.</summary>
    public bool IsSpecial { get; set; }
}
