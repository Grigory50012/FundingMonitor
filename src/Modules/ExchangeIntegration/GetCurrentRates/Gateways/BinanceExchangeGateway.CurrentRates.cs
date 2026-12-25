using Binance.Net.Enums;
using Binance.Net.Objects.Models.Futures;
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
                var instrumentsTask = GetInstrumentsAsync(token);
                await Task.WhenAll(markPricesTask, fundingInfoTask, quotesTask, volumesTask, instrumentsTask);

                var markPrices = await markPricesTask;
                EnsureSuccess(markPrices);
                var fundingInfo = await fundingInfoTask;
                var quotes = await quotesTask;
                var volumes = await volumesTask;
                var instruments = await instrumentsTask;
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
                    if (!IsTrading(instruments, item.Symbol, out var instrument))
                        continue;

                    symbols.Add(item.Symbol);
                    var quote = quotes.GetValueOrDefault(item.Symbol);
                    rates.Add(CreateCurrentRate(
                        item.Symbol,
                        item.MarkPrice,
                        item.FundingRate,
                        item.NextFundingTime,
                        info.IntervalHours,
                        quote.Bid,
                        quote.Ask,
                        volumes.TryGetValue(item.Symbol, out var volume) ? volume : null,
                        ToUsd(_cache.Get(item.Symbol), item.MarkPrice),
                        info.Cap,
                        info.Floor,
                        instrument));
                }

                _cache.StartRefresh(symbols, FetchOpenInterestAsync);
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
        _cache.GetVolumesAsync(() => GetOptionalAsync("GetVolumes", async () =>
        {
            var response = await _client.UsdFuturesApi.ExchangeData.GetTickersAsync(cancellationToken);
            EnsureSuccess(response);
            var tickers = response.Data ?? throw new InvalidOperationException("Exchange returned no ticker data.");
            return tickers
                .GroupBy(ticker => ticker.Symbol, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First().QuoteVolume, StringComparer.OrdinalIgnoreCase);
        }, cancellationToken), cancellationToken);

    private async Task<decimal> FetchOpenInterestAsync(string symbol, CancellationToken cancellationToken)
    {
        var response = await _client.UsdFuturesApi.ExchangeData.GetOpenInterestAsync(symbol, cancellationToken);
        EnsureSuccess(response);
        return response.Data?.OpenInterest ?? throw new InvalidOperationException("Binance returned no open interest.");
    }

    /// <summary>
    /// Status and delivery date of every USDⓈ-M symbol (exchangeInfo, weight 1, about 1 MB), read every
    /// few minutes. A delisted symbol stays TRADING in the "close only" period, so only the delivery
    /// date tells about the delisting.
    /// </summary>
    private Task<IReadOnlyDictionary<string, InstrumentStatus>?> GetInstrumentsAsync(CancellationToken cancellationToken) =>
        _instruments.GetAsync(Exchange, () => GetOptionalAsync("GetInstruments", async () =>
        {
            var response = await _client.UsdFuturesApi.ExchangeData.GetExchangeInfoAsync(cancellationToken);
            EnsureSuccess(response);
            var symbols = response.Data?.Symbols
                ?? throw new InvalidOperationException("Binance returned no instruments.");
            return symbols
                .GroupBy(symbol => symbol.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    group => group.Key,
                    group => new InstrumentStatus(
                        group.First().Status == SymbolStatus.Trading,
                        InstrumentCatalogCache.AsDelisting(AsUtc(group.First().DeliveryDate)),
                        ToAssetType(group.First())),
                    StringComparer.OrdinalIgnoreCase);
        }, cancellationToken), cancellationToken);

    /// <summary>
    /// From underlyingType: COIN and INDEX (BTCDOM, ALL) are crypto, EQUITY and its regional kinds
    /// (HK_, KR_, CN_, TW_EQUITY) are stocks, COMMODITY, FX and PREMARKET (pre-IPO) map as named.
    /// The SDK has no value for every kind (TW_EQUITY); an unknown kind of a TradFi contract counts
    /// as a stock, the most common TradFi kind.
    /// </summary>
    private static AssetType ToAssetType(BinanceFuturesUsdtSymbol symbol) => symbol.UnderlyingType switch
    {
        UnderlyingType.Equity or UnderlyingType.HkEquity or UnderlyingType.KrEquity or UnderlyingType.CnEquity => AssetType.Stock,
        UnderlyingType.Commodity => AssetType.Commodity,
        UnderlyingType.FxMarket or UnderlyingType.PreMarket => AssetType.Other,
        UnderlyingType.Coin or UnderlyingType.Index when !IsTradFi(symbol) => AssetType.Crypto,
        _ => IsTradFi(symbol) ? AssetType.Stock : AssetType.Crypto
    };

    private static bool IsTradFi(BinanceFuturesUsdtSymbol symbol) =>
        symbol.UnderlyingSubType?.Contains("TradFi", StringComparer.OrdinalIgnoreCase) == true;

    /// <summary>Funding interval and rate limits per symbol, from the same fundingInfo request.</summary>
    private async Task<Dictionary<string, BinanceFundingInfo>> GetFundingInfoAsync(
        CancellationToken cancellationToken) =>
        _cache.RememberFundingInfo(await GetOptionalAsync("GetFundingIntervals", async () =>
        {
            var response = await _client.UsdFuturesApi.ExchangeData.GetFundingInfoAsync(cancellationToken);
            EnsureSuccess(response);
            var intervals = response.Data
                ?? throw new InvalidOperationException("Binance returned no funding intervals.");

            return intervals
                .Where(info => ExchangeCatalog.IsValidSymbol(Exchange, info.Symbol) && info.FundingIntervalHours > 0)
                .ToDictionary(
                    info => info.Symbol,
                    info => new BinanceFundingInfo(info.FundingIntervalHours, info.AdjustedFundingRateCap,
                        info.AdjustedFundingRateFloor),
                    StringComparer.OrdinalIgnoreCase);
        }, cancellationToken));
}
