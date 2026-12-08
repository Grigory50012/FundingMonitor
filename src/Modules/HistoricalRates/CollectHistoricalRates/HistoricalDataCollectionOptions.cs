namespace FundingMonitor.HistoricalRates.CollectHistoricalRates;

public sealed class HistoricalDataCollectionOptions
{
    public const string SectionName = "HistoricalDataCollectionOptions";

    /// <summary>How many history requests run at once on one exchange.</summary>
    public int DefaultConcurrencyPerExchange { get; init; } = 10;
}
