using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class BinanceExchangeGateway
{
    /// <summary>
    /// Binance returns up to 1000 records, oldest first from the start time. One request is enough:
    /// the collector reads 31 days, at most 744 hourly payments plus the rare special ones of stock contracts.
    /// </summary>
    private const int PageLimit = 1000;

    public override Task<Result<IReadOnlyList<HistoricalRatePoint>>> GetHistoricalRatesAsync(
        HistoricalRatesRequest request,
        CancellationToken cancellationToken) =>
        ExecuteAsync<IReadOnlyList<HistoricalRatePoint>>(
            "GetHistoricalRates",
            async token =>
            {
                Logger.LogDebug("Requesting funding history page for {Exchange} {Symbol}: {From} to {To}",
                    Exchange.Value, request.Symbol.Value, request.From, request.To);
                var exchangeSymbol = ExchangeCatalog.FormatSymbol(Exchange, request.Symbol);
                var result = await _client.UsdFuturesApi.ExchangeData.GetFundingRatesAsync(
                    exchangeSymbol,
                    request.From.UtcDateTime,
                    request.To.UtcDateTime,
                    PageLimit,
                    token);
                EnsureSuccess(result);

                var data = result.Data
                           ?? throw new InvalidOperationException("Binance returned no funding history.");
                return data
                    .Select(item => CreateHistoricalRate(
                        item.Symbol,
                        item.FundingRate,
                        item.FundingTime,
                        IsSpecialRate(item.RateType)))
                    .ToArray();
            },
            cancellationToken);

    /// <summary>
    /// TradFi contracts get one-off rates for corporate events of the underlying asset (dividends,
    /// ETF distributions) with <c>rateType: Special</c>; regular payments have <c>Regular</c> or none.
    /// </summary>
    internal static bool IsSpecialRate(string? rateType) =>
        string.Equals(rateType, "Special", StringComparison.OrdinalIgnoreCase);
}
