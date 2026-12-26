using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal abstract partial class BaseExchangeGateway
{
    public virtual Task<Result<IReadOnlyList<HistoricalRatePoint>>?> GetAllHistoricalRatesAsync(
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken) =>
        Task.FromResult<Result<IReadOnlyList<HistoricalRatePoint>>?>(null);

    /// <summary>Guards against an exchange that ignores the end time and returns the same page forever.</summary>
    internal const int MaxHistoryPages = 50;

    /// <summary>
    /// Reads funding history from exchanges that return the newest records first and cap the page size
    /// (Bybit 200, OKX 100). Each next page ends just before the oldest record of the previous one,
    /// until a short page or the window start is reached.
    /// </summary>
    protected async Task<IReadOnlyList<HistoricalRatePoint>> ReadNewestFirstPagesAsync(
        HistoricalRatesRequest request,
        int pageLimit,
        Func<DateTimeOffset, CancellationToken, Task<IReadOnlyList<HistoricalRatePoint>>> readPageEndingAt,
        CancellationToken cancellationToken)
    {
        var points = new Dictionary<DateTimeOffset, HistoricalRatePoint>();
        var pageEnd = request.To;
        for (var page = 1; ; page++)
        {
            var batch = await readPageEndingAt(pageEnd, cancellationToken);
            foreach (var point in batch)
                points.TryAdd(point.FundingTime, point);

            if (batch.Count < pageLimit)
                break;
            var oldest = batch.Min(point => point.FundingTime);
            if (oldest <= request.From || oldest > pageEnd)
                break;
            if (page == MaxHistoryPages)
            {
                Logger.LogWarning(
                    "Funding history for {Exchange} {Symbol} stopped after {Pages} pages at {PageEnd}",
                    Exchange.Value, request.Symbol.Value, page, pageEnd);
                break;
            }

            pageEnd = oldest.AddMilliseconds(-1);
        }

        return points.Values.OrderBy(point => point.FundingTime).ToArray();
    }

    protected HistoricalRatePoint CreateHistoricalRate(
        string exchangeSymbol,
        decimal fundingRate,
        DateTime fundingTime,
        bool isSpecial = false) =>
        new(
            Exchange,
            ExchangeCatalog.NormalizeSymbol(Exchange, exchangeSymbol),
            fundingRate,
            AsUtc(fundingTime),
            TimeProvider.GetUtcNow(),
            isSpecial);
}
