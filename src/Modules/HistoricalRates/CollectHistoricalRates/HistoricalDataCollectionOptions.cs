namespace FundingMonitor.HistoricalRates.CollectHistoricalRates;

public sealed class HistoricalDataCollectionOptions
{
    public const string SectionName = "HistoricalDataCollectionOptions";

    public int DefaultConcurrencyPerExchange { get; init; } = 10;
    public int MaxRetries { get; init; } = 3;
    public int RetryDelaySeconds { get; init; } = 30;
}
