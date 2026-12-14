using Bybit.Net.Enums;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class BybitExchangeGateway
{
    /// <summary>The most Bybit gives for linear contracts in one request; the cost does not depend on depth.</summary>
    private const int OrderBookDepth = 1000;

    public override Task<Result<OrderBookSnapshot>> GetOrderBookAsync(
        Symbol symbol,
        CancellationToken cancellationToken) =>
        ExecuteAsync("GetOrderBook", async token =>
        {
            var result = await _client.V5Api.ExchangeData.GetOrderbookAsync(
                Category.Linear, ExchangeCatalog.FormatSymbol(Exchange, symbol), OrderBookDepth, token);
            EnsureSuccess(result);
            var data = result.Data ?? throw new InvalidOperationException("Bybit returned no order book.");
            return CreateOrderBook(symbol,
                data.Bids.Select(level => new OrderBookLevel(level.Price, level.Quantity)),
                data.Asks.Select(level => new OrderBookLevel(level.Price, level.Quantity)));
        }, cancellationToken);
}
