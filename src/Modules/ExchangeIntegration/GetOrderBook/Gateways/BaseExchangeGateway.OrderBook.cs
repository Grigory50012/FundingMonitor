using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal abstract partial class BaseExchangeGateway
{
    public abstract Task<Result<OrderBookSnapshot>> GetOrderBookAsync(
        Symbol symbol,
        CancellationToken cancellationToken);

    /// <summary>Drops empty and broken levels and sorts each side from the best price.</summary>
    protected OrderBookSnapshot CreateOrderBook(
        Symbol symbol,
        IEnumerable<OrderBookLevel> bids,
        IEnumerable<OrderBookLevel> asks) =>
        new(
            Exchange,
            symbol,
            bids.Where(IsValid).OrderByDescending(level => level.Price).ToArray(),
            asks.Where(IsValid).OrderBy(level => level.Price).ToArray(),
            TimeProvider.GetUtcNow());

    private static bool IsValid(OrderBookLevel level) => level is { Price: > 0m, Quantity: > 0m };
}
