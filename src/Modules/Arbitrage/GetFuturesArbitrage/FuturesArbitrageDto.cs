namespace FundingMonitor.Arbitrage.GetFuturesArbitrage;

public sealed record FuturesArbitrageDto(
    string Symbol,
    string ExchangeA,
    string ExchangeB,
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
    string ExchangeBUrl);
