using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;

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
                var fundingInfoTask = GetFundingInfoAsync(token);
                var quotesTask = GetBookQuotesAsync(token);
                var volumesTask = GetVolumesAsync(token);
                await Task.WhenAll(markPricesTask, fundingInfoTask, quotesTask, volumesTask);

                var markPrices = await markPricesTask;
                EnsureSuccess(markPrices);
                var fundingInfo = await fundingInfoTask;
                var quotes = await quotesTask;
                var volumes = await volumesTask;
                var data = markPrices.Data
                           ?? throw new InvalidOperationException("Binance returned no mark-price data.");
                var rates = new List<CurrentRateSnapshot>(data.Length);
                var symbols = new List<string>(data.Length);

                foreach (var item in data)
                {
                    if (!ExchangeCatalog.IsValidSymbol(Exchange, item.Symbol))
                        continue;
                    if (item.NextFundingTime < item.Timestamp)
                        continue;
                    if (!fundingInfo.TryGetValue(item.Symbol, out var info))
                        continue;

                    symbols.Add(item.Symbol);
                    var quote = quotes.GetValueOrDefault(item.Symbol);
                    rates.Add(CreateCurrentRate(
                        item.Symbol,
                        item.MarkPrice,
                        item.IndexPrice,
                        item.FundingRate,
                        item.NextFundingTime,
                        info.IntervalHours,
                        quote.Bid,
                        quote.Ask,
                        volumes.TryGetValue(item.Symbol, out var volume) ? volume : null,
                        ToUsd(_liquidity.Get(item.Symbol), item.MarkPrice),
                        info.Cap,
                        info.Floor));
                }

                _liquidity.StartRefresh(symbols, FetchOpenInterestAsync);
                return rates;
            },
            cancellationToken);

    private Task<Dictionary<string, (decimal? Bid, decimal? Ask)>> GetBookQuotesAsync(
        CancellationToken cancellationToken) =>
        GetOptionalAsync("GetQuotes", async () =>
        {
            var response = await _client.UsdFuturesApi.ExchangeData.GetBookPricesAsync(cancellationToken);
            EnsureSuccess(response);
            var quotes = response.Data ?? throw new InvalidOperationException("Exchange returned no quote data.");
            return quotes.ToDictionary(
                quote => quote.Symbol,
                quote => ((decimal?)quote.BestBidPrice, (decimal?)quote.BestAskPrice),
                StringComparer.OrdinalIgnoreCase);
        }, cancellationToken);

    /// <summary>24h volume in USDT (quote volume) for every symbol: one request of weight 40, cached for a minute.</summary>
    private Task<Dictionary<string, decimal>> GetVolumesAsync(CancellationToken cancellationToken) =>
        _liquidity.GetVolumesAsync(() => GetOptionalAsync("GetVolumes", async () =>
        {
            var response = await _client.UsdFuturesApi.ExchangeData.GetTickersAsync(cancellationToken);
            EnsureSuccess(response);
            var tickers = response.Data ?? throw new InvalidOperationException("Exchange returned no ticker data.");
            return tickers
                .GroupBy(ticker => ticker.Symbol, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First().QuoteVolume, StringComparer.OrdinalIgnoreCase);
        }, cancellationToken), cancellationToken);

    private async Task<decimal?> FetchOpenInterestAsync(string symbol, CancellationToken cancellationToken)
    {
        var response = await _client.UsdFuturesApi.ExchangeData.GetOpenInterestAsync(symbol, cancellationToken);
        return response.Success ? response.Data?.OpenInterest : null;
    }

    /// <summary>Funding interval and rate limits per symbol, from the same fundingInfo request.</summary>
    private async Task<Dictionary<string, (int IntervalHours, decimal? Cap, decimal? Floor)>> GetFundingInfoAsync(
        CancellationToken cancellationToken)
    {
        var result = await ExecuteAsync(
            "GetFundingIntervals",
            async token =>
            {
                var response = await _client.UsdFuturesApi.ExchangeData.GetFundingInfoAsync(token);
                EnsureSuccess(response);
                var intervals = response.Data
                    ?? throw new InvalidOperationException("Binance returned no funding intervals.");

                return intervals
                    .Where(info => ExchangeCatalog.IsValidSymbol(Exchange, info.Symbol) && info.FundingIntervalHours > 0)
                    .ToDictionary(
                        info => info.Symbol,
                        info => (info.FundingIntervalHours, (decimal?)info.AdjustedFundingRateCap,
                            (decimal?)info.AdjustedFundingRateFloor),
                        StringComparer.OrdinalIgnoreCase);
            },
            cancellationToken);

        return result.Value ?? new(StringComparer.OrdinalIgnoreCase);
    }
}
