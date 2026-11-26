namespace FundingMonitor.HistoricalRates.CleanupHistoricalRates;

internal sealed class HistoricalRatesCleanupOptions
{
    public const string SectionName = "HistoricalRatesCleanup";

    public int RetentionDays { get; init; } = 90;
    public TimeOnly RunAtMoscowTime { get; init; } = new(4, 0);
}
