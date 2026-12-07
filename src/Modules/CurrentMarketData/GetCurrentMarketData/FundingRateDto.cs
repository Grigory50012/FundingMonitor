using System.Text.Json.Serialization;

namespace FundingMonitor.CurrentMarketData.GetCurrentMarketData;

public sealed record FundingRateDto(
    string Exchange,
    string Symbol,
    decimal MarkPrice,
    decimal FundingRate,
    decimal Apr,
    int NumberOfPaymentsPerDay,
    [property: JsonRequired] DateTime? NextFundingTime,
    string ExchangeUrl);
