using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class BinanceExchangeGateway
{
    // One request is enough: Binance returns up to 1000 records, oldest first from the start time,
    // and a month of hourly payments is at most 744. A longer window would need forward paging.
    public override Task<Result<IReadOnlyList<HistoricalRatePoint>>> GetHistoricalRatesAsync(
        HistoricalRatesRequest request,
        CancellationToken cancellationToken) =>
        ExecuteAsync<IReadOnlyList<HistoricalRatePoint>>(
            "GetHistoricalRates",
            async token =>
            {
                Logger.LogDebug("Requesting funding history page for {Exchange} {Symbol}: {From} to {To}, limit {Limit}",
                    Exchange.Value, request.Symbol.Value, request.From, request.To, request.Limit);
                var exchangeSymbol = ExchangeCatalog.FormatSymbol(Exchange, request.Symbol);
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
