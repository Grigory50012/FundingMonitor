namespace FundingMonitor.HistoricalRates.GetHistory;

public sealed record HistoricalFundingRateDto(
    string Exchange,
    string Symbol,
    decimal FundingRate,
    DateTime FundingTime);
