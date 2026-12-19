using FundingMonitor.SharedKernel;

namespace FundingMonitor.HistoricalRates.Contracts;

/// <summary>One settled funding payment; the rate is a fraction per payment (0.0001 = 0.01%).</summary>
/// <param name="IsSpecial">
/// A one-off rate for a corporate event of the underlying asset (a dividend on a Binance TradFi
/// contract), not regular funding: statistics of the funding rate leave it out.
/// </param>
public sealed record FundingPaymentView(
    ExchangeId Exchange,
    Symbol Symbol,
    DateTimeOffset FundingTime,
    decimal FundingRate,
    bool IsSpecial = false);
