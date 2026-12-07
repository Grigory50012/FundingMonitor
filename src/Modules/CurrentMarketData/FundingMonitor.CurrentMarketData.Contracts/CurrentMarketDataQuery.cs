using FundingMonitor.SharedKernel;

namespace FundingMonitor.CurrentMarketData.Contracts;

public sealed record CurrentMarketDataQuery(
    string? Symbol,
    IReadOnlyCollection<ExchangeId>? Exchanges);
