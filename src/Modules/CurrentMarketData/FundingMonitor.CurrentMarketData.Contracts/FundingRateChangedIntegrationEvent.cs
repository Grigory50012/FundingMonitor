using FundingMonitor.SharedKernel;

namespace FundingMonitor.CurrentMarketData.Contracts;

public sealed record FundingRateChangedIntegrationEvent(
    Guid EventId,
    DateTimeOffset OccurredOnUtc,
    ExchangeId Exchange,
    Symbol Symbol,
    DateTimeOffset? NextFundingTime)
{
    // Wire contract shared by the publisher (CurrentMarketData) and the consumer (HistoricalRates).
    // The exchange keeps the module's former name: renaming it would change the broker topology.
    public const string ExchangeName = "current-rates.events";
    public const string MessageType = "funding-rate.changed";
    public const int MessageVersion = 1;

    public static string GetRoutingKey(ExchangeId exchange) =>
        $"{MessageType}.{exchange.Value.ToLowerInvariant()}";
}
