using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class BinanceExchangeGateway
{
    /// <summary>
    /// The history request without a symbol: records of every contract, oldest first, up to 1000 a page.
    /// The next page starts at the last time of the previous one, because payments of one hour share a few
    /// milliseconds and a page may end between them; repeated records are dropped.
    /// </summary>
    public override async Task<Result<IReadOnlyList<HistoricalRatePoint>>?> GetAllHistoricalRatesAsync(
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken) =>
        await ExecuteAsync<IReadOnlyList<HistoricalRatePoint>>(
            "GetAllHistoricalRates",
            async token =>
            {
                var points = new Dictionary<(string Symbol, DateTime Time), HistoricalRatePoint>();
                var pageStart = from.UtcDateTime;
                for (var page = 1; page <= MaxHistoryPages; page++)
                {
                    var result = await _client.UsdFuturesApi.ExchangeData.GetFundingRatesAsync(
                        null!, pageStart, to.UtcDateTime, PageLimit, token);
                    EnsureSuccess(result);
                    var data = result.Data
                               ?? throw new InvalidOperationException("Binance returned no funding history.");
                    foreach (var item in data)
                        if (ExchangeCatalog.IsValidSymbol(Exchange, item.Symbol))
                            points.TryAdd((item.Symbol, item.FundingTime), CreateHistoricalRate(
                                item.Symbol, item.FundingRate, item.FundingTime, IsSpecialRate(item.RateType)));

                    if (data.Length < PageLimit)
                        return points.Values.ToArray();
                    var last = data.Max(item => item.FundingTime);
                    if (last <= pageStart)
                        break;
                    pageStart = last;
                }

                // An incomplete answer would look like payments that are not published yet.
                throw new InvalidOperationException("Binance funding history of all contracts did not fit the pages.");
            },
            cancellationToken);
}
