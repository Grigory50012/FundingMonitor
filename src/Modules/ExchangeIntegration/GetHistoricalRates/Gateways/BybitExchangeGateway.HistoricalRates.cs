using CryptoExchange.Net.SharedApis;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class BybitExchangeGateway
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

                var symbolName = request.Symbol.Value;
                var quoteSeparator = symbolName.LastIndexOf('-');
                var symbol = new SharedSymbol(
                    TradingMode.PerpetualLinear,
                    symbolName[..quoteSeparator],
                    symbolName[(quoteSeparator + 1)..],
                    ExchangeCatalog.FormatSymbol(Exchange, request.Symbol));
                var historyRequest = new GetFundingRateHistoryRequest(
                    symbol, request.From.UtcDateTime, request.To.UtcDateTime, request.Limit);
                var result = await _client.V5Api.SharedClient.GetFundingRateHistoryAsync(historyRequest, ct: token);
                EnsureSuccess(result);

                var rates = result.Data ?? throw new InvalidOperationException("Bybit returned no funding history.");
                var observedAt = TimeProvider.GetUtcNow();
                return rates.Select(rate => new HistoricalRatePoint(
                    Exchange, request.Symbol, rate.FundingRate, AsUtc(rate.Timestamp), observedAt)).ToArray();
            },
            cancellationToken);
}
