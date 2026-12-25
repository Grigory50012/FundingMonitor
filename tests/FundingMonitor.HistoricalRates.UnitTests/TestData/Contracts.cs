using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.HistoricalRates.UnitTests.TestData;

internal static class Contracts
{
    /// <summary>A traded contract, on Binance by default; without a next payment its interval is unknown too.</summary>
    public static CurrentMarketDataView Contract(
        string symbol,
        DateTimeOffset? next,
        int interval = 8,
        ExchangeId? exchange = null) => new(
        exchange ?? ExchangeId.Parse("Binance"),
        Symbol.Create(symbol),
        MarkPrice: 100m,
        FundingRate: 0.0001m,
        FundingIntervalHours: next is null ? null : interval,
        NextFundingTime: next,
        LastSeenOnUtc: new DateTimeOffset(2026, 12, 8, 16, 0, 30, TimeSpan.Zero),
        Apr: 10m);
}
