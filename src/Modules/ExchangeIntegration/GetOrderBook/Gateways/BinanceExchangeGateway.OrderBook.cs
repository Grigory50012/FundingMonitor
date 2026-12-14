using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class BinanceExchangeGateway
{
    // Valid depths are 5–1000 in fixed steps. 500 levels cost weight 10 of the IP's 2400 a minute, shared with
    // rate collection: a page asking every 2 s costs 300 a minute, 1000 levels would cost 600.
    private const int OrderBookDepth = 500;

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
