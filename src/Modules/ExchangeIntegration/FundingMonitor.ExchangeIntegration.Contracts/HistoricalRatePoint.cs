using FundingMonitor.SharedKernel;

namespace FundingMonitor.ExchangeIntegration.Contracts;

/// <param name="IsSpecial">
/// A one-off rate for a corporate event of the underlying asset (Binance <c>rateType: Special</c>
/// on TradFi contracts, such as a dividend), not regular funding.
/// </param>
public sealed record HistoricalRatePoint(
    ExchangeId Exchange,
    Symbol Symbol,
    decimal FundingRate,
    DateTimeOffset FundingTime,
    DateTimeOffset CollectedOnUtc,
    bool IsSpecial = false);
