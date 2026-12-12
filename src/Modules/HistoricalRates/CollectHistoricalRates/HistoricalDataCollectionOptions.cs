namespace FundingMonitor.HistoricalRates.CollectHistoricalRates;

internal sealed class HistoricalDataCollectionOptions
{
    public const string SectionName = "HistoricalDataCollectionOptions";

    /// <summary>How many history requests run at once on one exchange.</summary>
    public int DefaultConcurrencyPerExchange { get; init; } = 10;
}
