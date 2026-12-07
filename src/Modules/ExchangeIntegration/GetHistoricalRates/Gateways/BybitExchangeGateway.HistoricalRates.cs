using Bybit.Net.Enums;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class BybitExchangeGateway
{
    /// <summary>Bybit returns at most 200 funding records per request, silently ignoring a larger limit.</summary>
    private const int PageLimit = 200;

    public override Task<Result<IReadOnlyList<HistoricalRatePoint>>> GetHistoricalRatesAsync(
        HistoricalRatesRequest request,
        CancellationToken cancellationToken) =>
        ExecuteAsync<IReadOnlyList<HistoricalRatePoint>>(
            "GetHistoricalRates",
            token =>
            {
                var exchangeSymbol = ExchangeCatalog.FormatSymbol(Exchange, request.Symbol);
                var pageLimit = Math.Min(request.Limit, PageLimit);
                // The raw V5 endpoint is used because the shared client filters records at the range
                // boundary, which makes a full page look short and stops the paging early.
                return ReadNewestFirstPagesAsync(request, pageLimit, async (pageEnd, pageToken) =>
                {
                    Logger.LogDebug("Requesting funding history page for {Exchange} {Symbol}: {From} to {To}",
                        Exchange.Value, request.Symbol.Value, request.From, pageEnd);
                    var result = await _client.V5Api.ExchangeData.GetFundingRateHistoryAsync(
                        Category.Linear, exchangeSymbol, request.From.UtcDateTime, pageEnd.UtcDateTime, pageLimit,
                        pageToken);
                    EnsureSuccess(result);

                    var rates = result.Data?.List
                                ?? throw new InvalidOperationException("Bybit returned no funding history.");
                    return rates
                        .Select(rate => CreateHistoricalRate(rate.Symbol, rate.FundingRate, rate.Timestamp))
                        .ToArray();
                }, token);
            },
            cancellationToken);
}
