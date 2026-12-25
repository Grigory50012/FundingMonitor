using System.Collections.Concurrent;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using OKX.Net.Enums;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class OkxExchangeGateway
{
    /// <summary>
    /// Coins per contract by instrument, updated by every read of the swap list: a rebase may change the size
    /// of a listed contract. Asked for separately only when the list has not been read yet.
    /// </summary>
    private static readonly ConcurrentDictionary<string, decimal> ContractValues = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The most OKX gives in one request.</summary>
    private const int OrderBookDepth = 400;

    /// <summary>OKX quotes the book in contracts (0.01 BTC each for BTC-USDT-SWAP); levels are returned in coins.</summary>
    public override Task<Result<OrderBookSnapshot>> GetOrderBookAsync(
        Symbol symbol,
        CancellationToken cancellationToken) =>
        ExecuteAsync("GetOrderBook", async token =>
        {
            var instrument = ExchangeCatalog.FormatSymbol(Exchange, symbol);
            var contractValueTask = GetContractValueAsync(instrument, token);
            var result = await _client.UnifiedApi.ExchangeData.GetOrderBookAsync(instrument, OrderBookDepth, token);
            EnsureSuccess(result);
            var data = result.Data ?? throw new InvalidOperationException("OKX returned no order book.");
            var contractValue = await contractValueTask;
            return CreateOrderBook(symbol,
                data.Bids.Select(level => new OrderBookLevel(level.Price, level.Quantity * contractValue)),
                data.Asks.Select(level => new OrderBookLevel(level.Price, level.Quantity * contractValue)));
        }, cancellationToken);

    private async Task<decimal> GetContractValueAsync(string instrument, CancellationToken cancellationToken)
    {
        if (ContractValues.TryGetValue(instrument, out var cached))
            return cached;

        var result = await _client.UnifiedApi.ExchangeData.GetSymbolsAsync(
            InstrumentType.Swap, symbol: instrument, ct: cancellationToken);
        EnsureSuccess(result);
        var value = result.Data?.FirstOrDefault()?.ContractValue
                    ?? throw new InvalidOperationException($"OKX returned no contract value for {instrument}.");
        if (value <= 0m)
            throw new InvalidOperationException($"OKX returned a non-positive contract value for {instrument}.");
        return ContractValues[instrument] = value;
    }
}
