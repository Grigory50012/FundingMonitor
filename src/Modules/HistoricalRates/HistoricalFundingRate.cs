using FundingMonitor.SharedKernel;

namespace FundingMonitor.HistoricalRates;

public sealed record HistoricalFundingRate(
    ExchangeId Exchange,
    Symbol Symbol,
    decimal FundingRate,
    DateTimeOffset FundingTime,
    DateTimeOffset CollectedOnUtc,
    bool IsSpecial = false);
