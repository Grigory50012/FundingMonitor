using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.Arbitrage.GetFundingArbitrage;

/// <summary>
/// Two legs of one coin on different exchanges, both with a known funding rate, interval
/// and upcoming payment. Short is the leg with the higher APR (ties: the exchange name first in order).
/// Funding rates are per payment, so they compare as they are; prices are compared per one coin.
/// </summary>
internal sealed record FundingArbitrageOpportunity
{
    private FundingArbitrageOpportunity(ArbitragePair pair)
    {
        Pair = pair;
        var (a, b) = (pair.A, pair.B);
        Short = a.Apr > b.Apr || (a.Apr == b.Apr && string.CompareOrdinal(a.Exchange.Value, b.Exchange.Value) < 0)
            ? a
            : b;
        Long = ReferenceEquals(Short, a) ? b : a;
    }

    public ArbitragePair Pair { get; }
    public CurrentMarketDataView A => Pair.A;
    public CurrentMarketDataView B => Pair.B;
    public CurrentMarketDataView Short { get; }
    public CurrentMarketDataView Long { get; }

    public Symbol Symbol => Pair.Coin;
    public decimal FundingRateA => A.FundingRate!.Value;
    public decimal FundingRateB => B.FundingRate!.Value;
    public int FundingIntervalHoursA => A.FundingIntervalHours!.Value;
    public int FundingIntervalHoursB => B.FundingIntervalHours!.Value;
    public int PaymentsA => 24 / FundingIntervalHoursA;
    public int PaymentsB => 24 / FundingIntervalHoursB;

    private decimal ShortBidPerCoin => Pair.PerCoin(Short, Short.BidPrice!.Value);
    private decimal LongAskPerCoin => Pair.PerCoin(Long, Long.AskPrice!.Value);

    /// <summary>Entry spread per one coin: sell the short leg at its bid, buy the long leg at its ask.</summary>
    public decimal PriceSpread => ShortBidPerCoin - LongAskPerCoin;
    public decimal PriceSpreadPercent => ArbitragePair.CalculatePriceSpreadPercent(ShortBidPerCoin, LongAskPerCoin);
    public decimal AprSpread => Math.Abs(A.Apr - B.Apr);

    /// <summary>Both payments are still ahead: after a payment the leg waits for its next quote.</summary>
    internal bool IsOpen(DateTimeOffset now) => Short.NextFundingTime > now && Long.NextFundingTime > now;

    /// <summary>Returns null when a leg lacks a funding rate, an interval or a future payment time.</summary>
    internal static FundingArbitrageOpportunity? TryCreate(ArbitragePair pair, DateTimeOffset now) =>
        HasFunding(pair.A, now) && HasFunding(pair.B, now) ? new FundingArbitrageOpportunity(pair) : null;

    private static bool HasFunding(CurrentMarketDataView rate, DateTimeOffset now) =>
        rate is { FundingRate: not null, FundingIntervalHours: > 0, BidPrice: not null, AskPrice: not null } &&
        rate.NextFundingTime > now;
}
