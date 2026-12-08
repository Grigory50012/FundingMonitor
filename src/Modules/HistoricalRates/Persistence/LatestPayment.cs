using FundingMonitor.SharedKernel;

namespace FundingMonitor.HistoricalRates.Persistence;

public sealed record LatestPayment(ExchangeId Exchange, Symbol Symbol, DateTimeOffset FundingTime);
