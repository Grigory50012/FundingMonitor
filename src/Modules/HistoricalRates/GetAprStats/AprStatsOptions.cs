namespace FundingMonitor.HistoricalRates.GetAprStats;

public sealed class AprStatsOptions
{
    public const string SectionName = "AprStats";

    public int CacheDurationMinutes { get; set; } = 5;
    public int MaxHistoryDays { get; set; } = 30;
    public List<int>? Periods { get; set; }
}
