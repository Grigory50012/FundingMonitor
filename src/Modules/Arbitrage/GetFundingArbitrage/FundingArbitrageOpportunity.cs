using FundingMonitor.SharedKernel;

namespace FundingMonitor.Arbitrage.GetFundingArbitrage;

internal sealed record FundingArbitrageOpportunity
{
    public required Symbol Symbol { get; init; }
    public required ExchangeId ExchangeA { get; init; }
    public required ExchangeId ExchangeB { get; init; }
    public required decimal BidPriceA { get; init; }
    public required decimal AskPriceA { get; init; }
    public required decimal BidPriceB { get; init; }
    public required decimal AskPriceB { get; init; }
    private decimal BidShort => ShortExchange == ExchangeA ? BidPriceA : BidPriceB;
    private decimal AskLong => ShortExchange == ExchangeA ? AskPriceB : AskPriceA;
    public decimal PriceSpread => BidShort - AskLong;
    public decimal PriceSpreadPercent => ArbitragePair.CalculatePriceSpreadPercent(BidShort, AskLong);
    public required decimal FundingRateA { get; init; }
    public required decimal FundingRateB { get; init; }
    public decimal FundingRateSpread => FundingRateA - FundingRateB;
    public required decimal AprA { get; init; }
    public required decimal AprB { get; init; }
    public int? FundingIntervalHoursA { get; init; }
    public int? FundingIntervalHoursB { get; init; }
    private bool HasKnownIntervals => FundingIntervalHoursA is > 0 && FundingIntervalHoursB is > 0;
    public decimal? AprSpread => HasKnownIntervals ? Math.Abs(AprA - AprB) : null;
    public DateTimeOffset NextFundingTimeA { get; init; }
    public DateTimeOffset NextFundingTimeB { get; init; }
    public required int PaymentsA { get; init; }
    public required int PaymentsB { get; init; }
    public DateTimeOffset LastSeenOnUtcA { get; init; }
    public DateTimeOffset LastSeenOnUtcB { get; init; }
    public decimal? Volume24hUsdA { get; init; }
    public decimal? Volume24hUsdB { get; init; }
    public decimal? OpenInterestUsdA { get; init; }
    public decimal? OpenInterestUsdB { get; init; }
    public decimal? FundingRateCapA { get; init; }
    public decimal? FundingRateCapB { get; init; }
    public decimal? FundingRateFloorA { get; init; }
    public decimal? FundingRateFloorB { get; init; }
    public ExchangeId? ShortExchange => HasKnownIntervals
        ? (AprA > AprB || (AprA == AprB && string.CompareOrdinal(ExchangeA.Value, ExchangeB.Value) < 0)
            ? ExchangeA : ExchangeB)
        : null;

    public ExchangeId? LongExchange => ShortExchange is { } shortExchange
        ? (shortExchange == ExchangeA ? ExchangeB : ExchangeA)
        : null;
}
