using FundingMonitor.SharedKernel;

namespace FundingMonitor.ExchangeIntegration.Contracts;

/// <summary>
/// Order book on request, as deep as the exchange gives in one cheap request (Binance 500, Bybit 1000,
/// OKX 400 levels a side); nothing is polled in the background.
/// </summary>
public interface IExchangeOrderBookModule
{
    /// <param name="symbol">Symbol as the exchange lists it, normalized (1000PEPE-USDT on Binance).</param>
    Task<Result<OrderBookSnapshot>> GetOrderBookAsync(
        ExchangeId exchange,
        Symbol symbol,
        CancellationToken cancellationToken);
}
