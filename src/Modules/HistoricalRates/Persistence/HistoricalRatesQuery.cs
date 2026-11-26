using FundingMonitor.SharedKernel;

namespace FundingMonitor.HistoricalRates.Persistence;

public sealed record HistoricalRatesQuery(
    Symbol Symbol,
    IReadOnlyCollection<ExchangeId>? Exchanges,
    DateTimeOffset? From,
    DateTimeOffset? To,
    int? Limit);
