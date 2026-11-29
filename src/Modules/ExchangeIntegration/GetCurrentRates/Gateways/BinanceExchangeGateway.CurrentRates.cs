using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class BinanceExchangeGateway
{
    public override Task<Result<IReadOnlyList<CurrentRateSnapshot>>> GetCurrentRatesAsync(
        CancellationToken cancellationToken) =>
        ExecuteAsync<IReadOnlyList<CurrentRateSnapshot>>(
            "GetCurrentRates",
            async token =>
            {
                var markPricesTask = _client.UsdFuturesApi.ExchangeData.GetMarkPricesAsync(token);
                var intervalsTask = GetFundingIntervalsAsync(token);
                var quotesTask = GetQuotesAsync(async () =>
                {
                    var response = await _client.UsdFuturesApi.ExchangeData.GetBookPricesAsync(token);
                    EnsureSuccess(response);
                    var data = response.Data ?? throw new InvalidOperationException("Exchange returned no quote data.");
                    return data.ToDictionary(item => item.Symbol,
                        item => ((decimal?)item.BestBidPrice, (decimal?)item.BestAskPrice),
                        StringComparer.OrdinalIgnoreCase);
                }, token);
                await Task.WhenAll(markPricesTask, intervalsTask, quotesTask);

                var markPrices = await markPricesTask;
                EnsureSuccess(markPrices);
                var intervals = await intervalsTask;
                var quotes = await quotesTask;
                var data = markPrices.Data
                           ?? throw new InvalidOperationException("Binance returned no mark-price data.");
                var rates = new List<CurrentRateSnapshot>(data.Length);

                foreach (var item in data)
                {
                    if (!ExchangeCatalog.IsValidSymbol(Exchange, item.Symbol))
                        continue;
                    if (item.NextFundingTime < item.Timestamp)
                        continue;
                    if (!intervals.TryGetValue(item.Symbol, out var intervalHours))
                        continue;

                    var quote = quotes.GetValueOrDefault(item.Symbol);
                    rates.Add(CreateCurrentRate(
                        item.Symbol,
                        item.MarkPrice,
                        item.IndexPrice,
                        item.FundingRate,
                        item.NextFundingTime,
                        intervalHours,
                        quote.Bid,
                        quote.Ask));
                }

                return rates;
            },
            cancellationToken);

    private async Task<Dictionary<string, int>> GetFundingIntervalsAsync(CancellationToken cancellationToken)
    {
        try
        {
            var result = await _client.UsdFuturesApi.ExchangeData.GetFundingInfoAsync(cancellationToken);
            if (!result.Success)
            {
                Logger.LogWarning("Funding intervals unavailable for {Exchange}; current snapshot may be incomplete: {ErrorCode}", Exchange.Value, result.Error?.ErrorCode);
                return new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            }

            var data = result.Data;
            if (data is null)
            {
                Logger.LogWarning("Funding intervals missing for {Exchange}; current snapshot may be incomplete", Exchange.Value);
                return new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            }

            return data
                .Where(info => ExchangeCatalog.IsValidSymbol(Exchange, info.Symbol) && info.FundingIntervalHours > 0)
                .ToDictionary(
                    info => info.Symbol,
                    info => info.FundingIntervalHours,
                    StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            Logger.LogWarning(exception, "Funding intervals unavailable for {Exchange}; current snapshot may be incomplete", Exchange.Value);
            return new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        }
    }
}
