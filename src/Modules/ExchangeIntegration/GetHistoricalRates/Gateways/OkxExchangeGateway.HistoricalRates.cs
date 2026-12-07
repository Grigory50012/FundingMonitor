using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class OkxExchangeGateway
{
    /// <summary>OKX returns at most 100 funding records per request.</summary>
    private const int PageLimit = 100;

    public override Task<Result<IReadOnlyList<HistoricalRatePoint>>> GetHistoricalRatesAsync(
        HistoricalRatesRequest request,
        CancellationToken cancellationToken) =>
        ExecuteAsync<IReadOnlyList<HistoricalRatePoint>>(
            "GetHistoricalRates",
            token => ReadNewestFirstPagesAsync(request, Math.Min(request.Limit, PageLimit), async (pageEnd, pageToken) =>
            {
                Logger.LogDebug("Requesting funding history page for {Exchange} {Symbol}: {From} to {To}",
                    Exchange.Value, request.Symbol.Value, request.From, pageEnd);
                var result = await _client.UnifiedApi.ExchangeData.GetFundingRateHistoryAsync(
                    ExchangeCatalog.FormatSymbol(Exchange, request.Symbol),
                    request.From.UtcDateTime,
                    pageEnd.UtcDateTime,
                    Math.Min(request.Limit, PageLimit),
                    pageToken);
                EnsureSuccess(result);

                var data = result.Data
                           ?? throw new InvalidOperationException("OKX returned no funding history.");
                return data
                    .Select(rate => CreateHistoricalRate(rate.Symbol, rate.FundingRate, rate.FundingTime))
                    .ToArray();
            }, token),
            cancellationToken);
}
