using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.Arbitrage.GetFundingArbitrage;

/// <summary>
/// Two legs of one coin on different exchanges, both with a known funding rate, interval
/// and upcoming payment. Short is the leg with the higher APR (ties: the exchange name first in order),
/// unless the direction is given: an open position keeps its own sides whatever the rates do.
/// Funding rates are per payment, so they compare as they are; prices are compared per one coin.
/// </summary>
internal sealed record FundingArbitrageOpportunity
{
    private FundingArbitrageOpportunity(ArbitragePair pair, CurrentMarketDataView? shortLeg = null)
    {
        Pair = pair;
        var (a, b) = (pair.A, pair.B);
        Short = shortLeg ?? (a.Apr > b.Apr || (a.Apr == b.Apr && string.CompareOrdinal(a.Exchange.Value, b.Exchange.Value) < 0)
            ? a
            : b);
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
    /// <summary>APR of the short leg minus the long one: negative when the given direction pays.</summary>
    public decimal AprSpread => Short.Apr - Long.Apr;

    /// <summary>
    /// For this long after a payment the exchange may still report it as the next one: on 24.12 Binance
    /// switched to the following payment 3 s after the hour, Bybit 8 s. Within it the leg counts as on its
    /// following payment, so the tables do not empty at the hour; after it the leg waits for a fresh quote.
    /// </summary>
    internal static readonly TimeSpan SettlementGrace = TimeSpan.FromMinutes(1);

    /// <summary>Both payments are still ahead, or have passed within <see cref="SettlementGrace"/>.</summary>
    internal bool IsOpen(DateTimeOffset now) =>
        Short.NextFundingTime > now - SettlementGrace && Long.NextFundingTime > now - SettlementGrace;

    /// <summary>
    /// The leg whose payment passed within <see cref="SettlementGrace"/>, moved to the payment after it,
    /// which the exchange reports a few seconds later; any other leg as it is.
    /// </summary>
    internal static CurrentMarketDataView OnUpcomingPayment(CurrentMarketDataView rate, DateTimeOffset now) =>
        rate is { NextFundingTime: { } next, FundingIntervalHours: > 0 and int hours } &&
        next <= now && now - next < SettlementGrace
            ? rate with { NextFundingTime = next.AddHours(hours) }
            : rate;

    /// <summary>Returns null when a leg lacks a funding rate, an interval or a future payment time.</summary>
    internal static FundingArbitrageOpportunity? TryCreate(ArbitragePair pair, DateTimeOffset now) =>
        HasFunding(pair.A, now) && HasFunding(pair.B, now) ? new FundingArbitrageOpportunity(pair) : null;

    /// <summary>
    /// The pair with the given exchange short, whatever the rates and prices. A leg that has just paid
    /// keeps its last payment time until its next quote: the position is still there. Returns null when
    /// the exchange is not a leg or a leg lacks a funding rate, an interval, a payment time or prices.
    /// </summary>
    internal static FundingArbitrageOpportunity? TryCreateDirected(ArbitragePair pair, ExchangeId shortExchange)
    {
        var shortLeg = pair.A.Exchange == shortExchange ? pair.A : pair.B.Exchange == shortExchange ? pair.B : null;
        return shortLeg is not null && HasQuote(pair.A) && HasQuote(pair.B)
            ? new FundingArbitrageOpportunity(pair, shortLeg)
            : null;
    }

    private static bool HasQuote(CurrentMarketDataView rate) =>
        rate is { FundingRate: not null, FundingIntervalHours: > 0, BidPrice: not null, AskPrice: not null, NextFundingTime: not null };

    private static bool HasFunding(CurrentMarketDataView rate, DateTimeOffset now) =>
        rate is { FundingRate: not null, FundingIntervalHours: > 0, BidPrice: not null, AskPrice: not null } &&
        rate.NextFundingTime > now - SettlementGrace;
}
