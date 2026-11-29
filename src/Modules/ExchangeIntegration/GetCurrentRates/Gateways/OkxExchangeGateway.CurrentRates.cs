using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using OKX.Net.Enums;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class OkxExchangeGateway
{
    public override Task<Result<IReadOnlyList<CurrentRateSnapshot>>> GetCurrentRatesAsync(
        CancellationToken cancellationToken) =>
        ExecuteAsync<IReadOnlyList<CurrentRateSnapshot>>(
            "GetCurrentRates",
            async token =>
            {
                var swapSymbolsTask = GetSwapSymbolsAsync(token);
                var markPricesTask = GetMarkPricesMapAsync(token);
                var indexPricesTask = GetIndexPricesMapAsync(token);
                var fundingRatesTask = _client.UnifiedApi.ExchangeData.GetFundingRatesAsync("ANY", token);
                var quotesTask = GetBookQuotesAsync(token);
                await Task.WhenAll(swapSymbolsTask, markPricesTask, indexPricesTask, fundingRatesTask, quotesTask);

                var swapSymbols = await swapSymbolsTask;
                var markPrices = await markPricesTask;
                var indexPrices = await indexPricesTask;
                var fundingResult = await fundingRatesTask;
                EnsureSuccess(fundingResult);
                var fundingRates = fundingResult.Data
                    ?? throw new InvalidOperationException("OKX returned no funding rates.");
                var quotes = await quotesTask;
                var rates = new List<CurrentRateSnapshot>(swapSymbols.Count);

                foreach (var rate in fundingRates)
                {
                    if (!swapSymbols.Contains(rate.Symbol))
                        continue;
                    var quote = quotes.GetValueOrDefault(rate.Symbol);
                    rates.Add(CreateCurrentRate(
                        rate.Symbol,
                        markPrices.GetValueOrDefault(rate.Symbol),
                        indexPrices.GetValueOrDefault(rate.Symbol),
                        rate.FundingRate,
                        rate.FundingTime,
                        CalculateFundingIntervalHours(rate.FundingTime, rate.NextFundingTime),
                        quote.Bid,
                        quote.Ask));
                }

                return rates;
            },
            cancellationToken);

    private Task<Dictionary<string, (decimal? Bid, decimal? Ask)>> GetBookQuotesAsync(
        CancellationToken cancellationToken) =>
        GetQuotesAsync(async () =>
        {
            var response = await _client.UnifiedApi.ExchangeData.GetTickersAsync(
                InstrumentType.Swap, ct: cancellationToken);
            EnsureSuccess(response);
            var tickers = response.Data ?? throw new InvalidOperationException("Exchange returned no quote data.");
            return tickers.ToDictionary(
                ticker => ticker.Symbol,
                ticker => (ticker.BestBidPrice, ticker.BestAskPrice),
                StringComparer.OrdinalIgnoreCase);
        }, cancellationToken);

    private async Task<HashSet<string>> GetSwapSymbolsAsync(CancellationToken cancellationToken)
    {
        var result = await _client.UnifiedApi.ExchangeData.GetSymbolsAsync(
            InstrumentType.Swap,
            ct: cancellationToken);
        EnsureSuccess(result);
        var data = result.Data
                   ?? throw new InvalidOperationException("OKX returned no instruments.");
        return data
            .Where(item => ExchangeCatalog.IsValidSymbol(Exchange, item.Symbol))
            .Select(item => item.Symbol)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private async Task<Dictionary<string, decimal>> GetMarkPricesMapAsync(
        CancellationToken cancellationToken)
    {
        var result = await _client.UnifiedApi.ExchangeData.GetMarkPricesAsync(
            InstrumentType.Swap,
            ct: cancellationToken);
        EnsureSuccess(result);
        var data = result.Data
                   ?? throw new InvalidOperationException("OKX returned no mark prices.");
        return data
            .Where(item => ExchangeCatalog.IsValidSymbol(Exchange, item.Symbol))
            .ToDictionary(
                item => item.Symbol,
                item => item.MarkPrice ?? 0,
                StringComparer.OrdinalIgnoreCase);
    }

    private async Task<Dictionary<string, decimal>> GetIndexPricesMapAsync(
        CancellationToken cancellationToken)
    {
        var result = await _client.UnifiedApi.ExchangeData.GetIndexTickersAsync(
            "USDT",
            ct: cancellationToken);
        EnsureSuccess(result);
        var data = result.Data
                   ?? throw new InvalidOperationException("OKX returned no index prices.");
        return data.ToDictionary(
            item => item.Symbol.EndsWith("-SWAP", StringComparison.OrdinalIgnoreCase)
                ? item.Symbol
                : $"{item.Symbol}-SWAP",
            item => item.IndexPrice ?? 0,
            StringComparer.OrdinalIgnoreCase);
    }

    private static int? CalculateFundingIntervalHours(DateTime fundingTime, DateTime nextFundingTime)
    {
        if (fundingTime == default || nextFundingTime == default)
            return null;
        var hours = (nextFundingTime - fundingTime).TotalHours;
        return hours is > 0 and <= 24 && hours == Math.Truncate(hours) ? (int)hours : null;
    }
}
