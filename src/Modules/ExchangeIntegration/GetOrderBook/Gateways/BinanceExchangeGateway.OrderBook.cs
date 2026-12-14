using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class BinanceExchangeGateway
{
    // 100 levels cost weight 5 of Binance's 2400 a minute (500 levels cost 10): enough for a few open pages.
    private const int OrderBookDepth = 100;

    public override Task<Result<OrderBookSnapshot>> GetOrderBookAsync(
        Symbol symbol,
        CancellationToken cancellationToken) =>
        ExecuteAsync("GetOrderBook", async token =>
        {
            var result = await _client.UsdFuturesApi.ExchangeData.GetOrderBookAsync(
                ExchangeCatalog.FormatSymbol(Exchange, symbol), OrderBookDepth, token);
            EnsureSuccess(result);
            var data = result.Data ?? throw new InvalidOperationException("Binance returned no order book.");
            return CreateOrderBook(symbol,
                data.Bids.Select(level => new OrderBookLevel(level.Price, level.Quantity)),
                data.Asks.Select(level => new OrderBookLevel(level.Price, level.Quantity)));
        }, cancellationToken);
}
