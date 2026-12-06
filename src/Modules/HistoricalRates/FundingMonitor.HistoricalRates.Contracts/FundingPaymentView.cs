using FundingMonitor.SharedKernel;

namespace FundingMonitor.HistoricalRates.Contracts;

/// <summary>One settled funding payment; the rate is a fraction per payment (0.0001 = 0.01%).</summary>
public sealed record FundingPaymentView(
    ExchangeId Exchange,
    Symbol Symbol,
    DateTimeOffset FundingTime,
    decimal FundingRate);
