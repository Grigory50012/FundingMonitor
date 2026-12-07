using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.HistoricalRates.CollectHistoricalRates;

public static class RabbitMqTopology
{
    public const string ExchangeName = FundingRateChangedIntegrationEvent.ExchangeName;
    public const string DeadQueueName = "historical-rates.dead";
    public const string DeadRoutingKey = "historical-rates.dead";

    public static readonly IReadOnlyList<string> CollectionQueues =
        Array.AsReadOnly(ExchangeId.Supported.Select(GetQueueName).ToArray());

    public static readonly IReadOnlyList<string> AllQueues =
        [.. CollectionQueues, DeadQueueName];

    public static string GetQueueName(ExchangeId exchange) =>
        $"historical-rates.collect.{exchange.Value.ToLowerInvariant()}";

    public static string GetRoutingKey(ExchangeId exchange) =>
        FundingRateChangedIntegrationEvent.GetRoutingKey(exchange);
}
