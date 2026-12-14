using FundingMonitor.SharedKernel;

namespace FundingMonitor.ExchangeIntegration.Contracts;

/// <summary>One price level: quantity in units of the exchange symbol (1000PEPE on Binance), not contracts.</summary>
public sealed record OrderBookLevel(decimal Price, decimal Quantity);

/// <summary>Top of an order book: bids from the best (highest) down, asks from the best (lowest) up.</summary>
public sealed record OrderBookSnapshot(
    ExchangeId Exchange,
    Symbol Symbol,
    IReadOnlyList<OrderBookLevel> Bids,
    IReadOnlyList<OrderBookLevel> Asks,
    DateTimeOffset ObservedOnUtc);
