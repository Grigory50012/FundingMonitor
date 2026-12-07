using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.Arbitrage.GetFundingArbitrage;

/// <summary>
/// Two legs of one symbol on different exchanges, both with a known funding rate, interval
/// and upcoming payment. Short is the leg with the higher APR (ties: the exchange name first in order).
/// </summary>
internal sealed record FundingArbitrageOpportunity
{
    private FundingArbitrageOpportunity(CurrentMarketDataView a, CurrentMarketDataView b)
    {
        A = a;
        B = b;
        Short = a.Apr > b.Apr || (a.Apr == b.Apr && string.CompareOrdinal(a.Exchange.Value, b.Exchange.Value) < 0)
            ? a
            : b;
        Long = ReferenceEquals(Short, a) ? b : a;
    }

    public CurrentMarketDataView A { get; }
    public CurrentMarketDataView B { get; }
    public CurrentMarketDataView Short { get; }
    public CurrentMarketDataView Long { get; }

    public Symbol Symbol => A.Symbol;
    public decimal FundingRateA => A.FundingRate!.Value;
    public decimal FundingRateB => B.FundingRate!.Value;
    public int FundingIntervalHoursA => A.FundingIntervalHours!.Value;
    public int FundingIntervalHoursB => B.FundingIntervalHours!.Value;
    public int PaymentsA => 24 / FundingIntervalHoursA;
    public int PaymentsB => 24 / FundingIntervalHoursB;

    public decimal PriceSpread => Short.BidPrice!.Value - Long.AskPrice!.Value;
    public decimal PriceSpreadPercent =>
        ArbitragePair.CalculatePriceSpreadPercent(Short.BidPrice!.Value, Long.AskPrice!.Value);
    public decimal FundingRateSpread => FundingRateA - FundingRateB;
    public decimal AprSpread => Math.Abs(A.Apr - B.Apr);

    /// <summary>Returns null when a leg lacks a funding rate, an interval or a future payment time.</summary>
    internal static FundingArbitrageOpportunity? TryCreate(ArbitragePair pair, DateTimeOffset now) =>
        HasFunding(pair.A, now) && HasFunding(pair.B, now) ? new FundingArbitrageOpportunity(pair.A, pair.B) : null;

    private static bool HasFunding(CurrentMarketDataView rate, DateTimeOffset now) =>
        rate is { FundingRate: not null, FundingIntervalHours: > 0, BidPrice: not null, AskPrice: not null } &&
        rate.NextFundingTime > now;
}
