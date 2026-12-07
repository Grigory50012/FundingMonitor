using FundingMonitor.SharedKernel;

namespace FundingMonitor.CurrentMarketData.Contracts;

public sealed record FundingRateChangedIntegrationEvent(
    Guid EventId,
    DateTimeOffset OccurredOnUtc,
    ExchangeId Exchange,
    Symbol Symbol,
    DateTimeOffset? NextFundingTime);
