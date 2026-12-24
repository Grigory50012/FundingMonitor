namespace FundingMonitor.Arbitrage.GetFundingArbitrage;

/// <summary>
/// One funding arbitrage pair. Symbol is the coin; SymbolA/SymbolB are the exchange symbols, which may
/// carry a contract multiplier (1000PEPE-USDT, MultiplierA = 1000). Bid and ask prices are as on the
/// exchange; PriceSpread and PriceSpreadPercent compare the prices of one coin. DelistingOnUtcA/B is the
/// settlement time of an announced delisting of the leg, null when none is announced. AssetType is what
/// the pair tracks: crypto, stock, commodity or other. MarkPriceA/B is the mark price of the leg, as on the
/// exchange: exchanges value positions and their unrealized P&amp;L by it. FundingRateHeldA/B: the exchange has
/// no forecast for the new interval yet (Bybit, about a minute after a payment), so the rate is the last one.
/// </summary>
public sealed record FundingArbitrageDto(
    string Symbol,
    string ExchangeA,
    string ExchangeB,
    string SymbolA,
    string SymbolB,
    int MultiplierA,
    int MultiplierB,
    decimal BidPriceA,
    decimal AskPriceA,
    decimal BidPriceB,
    decimal AskPriceB,
    decimal PriceSpread,
    decimal PriceSpreadPercent,
    decimal FundingRateA,
    decimal FundingRateB,
    decimal AprA,
    decimal AprB,
    decimal AprSpread,
    int FundingIntervalHoursA,
    int FundingIntervalHoursB,
    int PaymentsA,
    int PaymentsB,
    string ShortExchange,
    string LongExchange,
    string ExchangeAUrl,
    string ExchangeBUrl,
    DateTimeOffset NextFundingTimeA,
    DateTimeOffset NextFundingTimeB,
    decimal? SpreadApr1d = null,
    decimal? SpreadApr3d = null,
    decimal? SpreadApr7d = null,
    decimal? PositiveShare7d = null,
    decimal? HistoryDays = null,
    DateTimeOffset? LastSeenOnUtcA = null,
    DateTimeOffset? LastSeenOnUtcB = null,
    decimal? PositiveStreakDays = null,
    decimal? Volume24hUsdA = null,
    decimal? Volume24hUsdB = null,
    decimal? OpenInterestUsdA = null,
    decimal? OpenInterestUsdB = null,
    decimal? FundingRateCapA = null,
    decimal? FundingRateCapB = null,
    decimal? FundingRateFloorA = null,
    decimal? FundingRateFloorB = null,
    DateTimeOffset? DelistingOnUtcA = null,
    DateTimeOffset? DelistingOnUtcB = null,
    string AssetType = "crypto",
    decimal? MarkPriceA = null,
    decimal? MarkPriceB = null,
    bool FundingRateHeldA = false,
    bool FundingRateHeldB = false);
