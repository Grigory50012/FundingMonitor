using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class BinanceExchangeGateway
{
    public override Task<Result<IReadOnlyList<HistoricalRatePoint>>> GetHistoricalRatesAsync(
        HistoricalRatesRequest request,
        CancellationToken cancellationToken) =>
        ExecuteAsync<IReadOnlyList<HistoricalRatePoint>>(
            "GetHistoricalRates",
            async token =>
            {
                Logger.LogDebug("Requesting funding history page for {Exchange} {Symbol}: {From} to {To}, limit {Limit}",
                    Exchange.Value, request.Symbol.Value, request.From, request.To, request.Limit);
                var exchangeSymbol = SymbolNormalizer.ToExchangeSymbol(request.Symbol, Exchange);
                var result = await _client.UsdFuturesApi.ExchangeData.GetFundingRatesAsync(
                    exchangeSymbol,
                    request.From.UtcDateTime,
                    request.To.UtcDateTime,
                    request.Limit,
                    token);
                EnsureSuccess(result);

                var data = result.Data
                           ?? throw new InvalidOperationException("Binance returned no funding history.");
                return data
                    .Select(item => CreateHistoricalRate(
                        item.Symbol,
                        item.FundingRate,
                        item.FundingTime))
                    .ToArray();
            },
            cancellationToken);
}
