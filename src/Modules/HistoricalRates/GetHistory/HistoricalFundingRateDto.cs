namespace FundingMonitor.HistoricalRates.GetHistory;

/// <param name="IsSpecial">
/// A one-off rate for a corporate event of the underlying asset (a dividend on a Binance TradFi
/// contract), not regular funding: APR and the spread leave it out, the chart marks it apart.
/// </param>
public sealed record HistoricalFundingRateDto(
    string Exchange,
    string Symbol,
    decimal FundingRate,
    DateTime FundingTime,
    bool IsSpecial);
