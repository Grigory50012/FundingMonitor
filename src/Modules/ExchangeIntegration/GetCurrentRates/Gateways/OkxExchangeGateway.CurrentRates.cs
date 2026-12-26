using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using OKX.Net.Enums;
using OKX.Net.Objects.Market;
using OKX.Net.Objects.Public;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class OkxExchangeGateway
{
    public override Task<Result<CurrentRates>> GetCurrentRatesAsync(
        CancellationToken cancellationToken) =>
        ExecuteAsync<CurrentRates>(
            "GetCurrentRates",
            async token =>
            {
                var swapSymbolsTask = GetSwapSymbolsAsync(token);
                var markPricesTask = GetMarkPricesMapAsync(token);
                var fundingRatesTask = _client.UnifiedApi.ExchangeData.GetFundingRatesAsync("ANY", token);
                var tickersTask = GetTickersAsync(token);
                var openInterestTask = GetOpenInterestAsync(token);
                await Task.WhenAll(swapSymbolsTask, markPricesTask, fundingRatesTask, tickersTask, openInterestTask);

                var swapSymbols = await swapSymbolsTask;
                var markPrices = await markPricesTask;
                var fundingResult = await fundingRatesTask;
                EnsureSuccess(fundingResult);
                var fundingRates = fundingResult.Data
                    ?? throw new InvalidOperationException("OKX returned no funding rates.");
                var tickers = await tickersTask;
                var openInterest = await openInterestTask;
                var rates = new List<CurrentRateSnapshot>(swapSymbols.Count);

                foreach (var rate in fundingRates)
                {
                    // Only listed swaps: the funding rates request covers every instrument type.
                    if (!swapSymbols.TryGetValue(rate.Symbol, out var instrument) || !instrument.Trading)
                        continue;
                    var ticker = tickers.GetValueOrDefault(rate.Symbol);
                    decimal? markPrice = markPrices.TryGetValue(rate.Symbol, out var mark) ? mark : null;
                    rates.Add(CreateCurrentRate(
                        rate.Symbol,
                        markPrice,
                        rate.FundingRate,
                        rate.FundingTime,
                        CalculateFundingIntervalHours(rate.FundingTime, rate.NextFundingTime),
                        ticker?.BestBidPrice,
                        ticker?.BestAskPrice,
                        // For swaps OKX gives the 24h volume in coins (volCcy24h), which the SDK names QuoteVolume.
                        ToUsd(ticker?.QuoteVolume, ticker?.LastPrice ?? markPrice),
                        openInterest.TryGetValue(rate.Symbol, out var usd) ? usd : null,
                        rate.MaxFundingRate,
                        rate.MinFundingRate,
                        instrument));
                }

                return new CurrentRates(rates, TradingSymbols(swapSymbols));
            },
            cancellationToken);

    private Task<Dictionary<string, OKXTicker>> GetTickersAsync(CancellationToken cancellationToken) =>
        GetOptionalAsync("GetTickers", async () =>
        {
            var response = await _client.UnifiedApi.ExchangeData.GetTickersAsync(
                InstrumentType.Swap, ct: cancellationToken);
            EnsureSuccess(response);
            var tickers = response.Data ?? throw new InvalidOperationException("Exchange returned no quote data.");
            return tickers.ToDictionary(ticker => ticker.Symbol, StringComparer.OrdinalIgnoreCase);
        }, cancellationToken);

    private Task<Dictionary<string, decimal>> GetOpenInterestAsync(CancellationToken cancellationToken) =>
        GetOptionalAsync("GetOpenInterest", async () =>
        {
            var response = await _client.UnifiedApi.ExchangeData.GetOpenInterestsAsync(
                InstrumentType.Swap, ct: cancellationToken);
            EnsureSuccess(response);
            var items = response.Data ?? throw new InvalidOperationException("Exchange returned no open interest.");
            return items
                .Where(item => item.OpenInterestUsd is not null)
                .ToDictionary(item => item.Symbol, item => item.OpenInterestUsd!.Value, StringComparer.OrdinalIgnoreCase);
        }, cancellationToken);

    /// <summary>
    /// Swap instruments with their state, read every cycle. Anything but live (rebase for a corporate
    /// event of the underlying, suspend, preopen) is not traded and keeps a frozen price.
    /// </summary>
    private async Task<Dictionary<string, InstrumentStatus>> GetSwapSymbolsAsync(CancellationToken cancellationToken)
    {
        var result = await _client.UnifiedApi.ExchangeData.GetSymbolsAsync(
            InstrumentType.Swap,
            ct: cancellationToken);
        EnsureSuccess(result);
        var data = result.Data
                   ?? throw new InvalidOperationException("OKX returned no instruments.");
        foreach (var item in data)
            if (item.ContractValue is > 0m and var contractValue)
                ContractValues[item.Symbol] = contractValue;
        return data
            .Where(item => ExchangeCatalog.IsValidSymbol(Exchange, item.Symbol))
            .GroupBy(item => item.Symbol, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => new InstrumentStatus(
                    group.First().State == InstrumentState.Live,
                    InstrumentCatalogCache.AsDelisting(group.First().ExpiryTime is { } time ? AsUtc(time) : null),
                    ToAssetType(group.First())),
                StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// From instCategory: 3 is stocks and ETFs, 4 commodities, 5 forex and 6 bonds Other, 1 or none
    /// crypto. Pre-IPO contracts (OPENAI) share category 3 with stocks and differ by ruleType
    /// pre_market, so they count as Other.
    /// </summary>
    private static AssetType ToAssetType(OKXInstrument instrument) =>
        instrument.RuleType == SymbolRuleType.PreMarket ? AssetType.Other : instrument.SymbolCategory switch
        {
            SymbolCategory.Stocks => AssetType.Stock,
            SymbolCategory.Commodities => AssetType.Commodity,
            SymbolCategory.Forex or SymbolCategory.Bonds => AssetType.Other,
            _ => AssetType.Crypto
        };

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
            .Where(item => item.MarkPrice is > 0m && ExchangeCatalog.IsValidSymbol(Exchange, item.Symbol))
            .ToDictionary(
                item => item.Symbol,
                item => item.MarkPrice!.Value,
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
