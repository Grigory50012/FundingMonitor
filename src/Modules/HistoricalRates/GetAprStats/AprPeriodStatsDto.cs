namespace FundingMonitor.HistoricalRates.GetAprStats;

public sealed record AprPeriodStatsDto(
    string Exchange,
    string Period,
    int Days,
    decimal Apr,
    decimal TotalFundingRatePercent,
    int PaymentsCount,
    decimal AvgFundingRatePercent);
