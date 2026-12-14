namespace FundingMonitor.CurrentMarketData.GetOrderBook;

/// <summary>Quantity in units of the exchange symbol (1000PEPE on Binance), already converted from OKX contracts.</summary>
public sealed record OrderBookLevelDto(decimal Price, decimal Quantity);

/// <summary>Bids from the best price down, asks from the best price up; up to 500 levels each on Binance, 1000 on Bybit, 400 on OKX.</summary>
public sealed record OrderBookDto(
    string Exchange,
    string Symbol,
    List<OrderBookLevelDto> Bids,
    List<OrderBookLevelDto> Asks,
    DateTime ObservedOnUtc);
