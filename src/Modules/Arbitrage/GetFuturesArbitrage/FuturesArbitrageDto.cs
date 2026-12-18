namespace FundingMonitor.Arbitrage.GetFuturesArbitrage;

/// <summary>
/// One futures price arbitrage pair, with symbols and prices as in <see cref="GetFundingArbitrage.FundingArbitrageDto"/>.
/// </summary>
public sealed record FuturesArbitrageDto(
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
    decimal? AprSpread,
    string ShortExchange,
    string LongExchange,
    string ExchangeAUrl,
    string ExchangeBUrl,
    decimal? Volume24hUsdA = null,
    decimal? Volume24hUsdB = null,
    decimal? OpenInterestUsdA = null,
    decimal? OpenInterestUsdB = null,
    DateTimeOffset? DelistingOnUtcA = null,
    DateTimeOffset? DelistingOnUtcB = null,
    string AssetType = "crypto");
