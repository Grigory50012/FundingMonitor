using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class OkxExchangeGateway
{
    public override Task<Result<IReadOnlyList<HistoricalRatePoint>>> GetHistoricalRatesAsync(
        HistoricalRatesRequest request,
        CancellationToken cancellationToken) =>
        ExecuteAsync<IReadOnlyList<HistoricalRatePoint>>(
            "GetHistoricalRates",
            async token =>
            {
                var pageLimit = Math.Min(request.Limit, 100);
                Logger.LogDebug("Requesting funding history page for {Exchange} {Symbol}: {From} to {To}, limit {Limit}",
                    Exchange.Value, request.Symbol.Value, request.From, request.To, pageLimit);
                var exchangeSymbol = SymbolNormalizer.ToExchangeSymbol(request.Symbol, Exchange);
                var result = await _client.UnifiedApi.ExchangeData.GetFundingRateHistoryAsync(
                    exchangeSymbol,
                    request.From.UtcDateTime,
                    request.To.UtcDateTime,
                    pageLimit,
                    token);
                EnsureSuccess(result);

                var data = result.Data
                           ?? throw new InvalidOperationException("OKX returned no funding history.");
                return data
                    .Select(rate => CreateHistoricalRate(
                        rate.Symbol,
                        rate.FundingRate,
                        rate.FundingTime))
                    .ToArray();
            },
            cancellationToken);
}
