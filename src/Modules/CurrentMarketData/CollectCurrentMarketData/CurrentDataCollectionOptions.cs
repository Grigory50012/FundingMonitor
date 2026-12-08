namespace FundingMonitor.CurrentMarketData.CollectCurrentMarketData;

internal sealed class CurrentDataCollectionOptions
{
    public const string SectionName = "CurrentDataCollectionOptions";

    public int UpdateIntervalSeconds { get; set; } = 5;

    public int DeactivateMissingAfterMinutes { get; set; } = 5;
}
