using Bybit.Net.Enums;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal sealed partial class BybitExchangeGateway
{
    public override Task<Result<IReadOnlyList<CurrentRateSnapshot>>> GetCurrentRatesAsync(
        CancellationToken cancellationToken) =>
        ExecuteAsync<IReadOnlyList<CurrentRateSnapshot>>(
            "GetCurrentRates",
            async token =>
            {
                var instrumentsTask = GetInstrumentsAsync(token);
                var result = await _client.V5Api.ExchangeData.GetLinearInverseTickersAsync(
                    Category.Linear,
                    ct: token);
                EnsureSuccess(result);
                var instruments = await instrumentsTask;

                var data = result.Data
                           ?? throw new InvalidOperationException("Bybit returned no ticker data.");
                var rates = new List<CurrentRateSnapshot>(data.List.Length);
                foreach (var item in data.List)
                {
                    if (!ExchangeCatalog.IsValidSymbol(Exchange, item.Symbol))
                        continue;
                    if (!IsTrading(instruments, item.Symbol, out var instrument))
                        continue;
                    var rate = CreateCurrentRate(
                        item.Symbol,
                        item.MarkPrice,
                        item.FundingRate,
                        item.NextFundingTime,
                        item.FundingInterval,
                        item.BestBidPrice,
                        item.BestAskPrice,
                        item.Turnover24h,
                        // openInterest counts both sides (longs + shorts); the site, Binance and OKX
                        // show one side, which Bybit gives as singleOpenInterestValue.
                        item.SingleOpenInterestValue ?? item.OpenInterestValue / 2m,
                        // Bybit gives one cap for both directions.
                        item.FundingCap,
                        -item.FundingCap,
                        instrument);
                    var (forecast, held) = _forecasts.Apply(
                        item.Symbol, rate.FundingRate, rate.NextFundingTime, rate.FundingIntervalHours, rate.ObservedOnUtc);
                    rates.Add(held ? rate with { FundingRate = forecast, FundingRateHeld = true } : rate);
                }

                return rates;
            },
            cancellationToken);

    /// <summary>Bybit statuses of a contract that is not traded: not opened yet, settling or closed.</summary>
    private static readonly HashSet<SymbolStatus> StoppedStatuses =
        [SymbolStatus.PendingOpen, SymbolStatus.Settling, SymbolStatus.Delivering, SymbolStatus.Closed];

    /// <summary>
    /// From symbolType: stock, ETF and xStocks are stocks, commodity a commodity, forex Other; empty,
    /// innovation and adventure are crypto.
    /// </summary>
    private static AssetType ToAssetType(SymbolType? type) => type switch
    {
        SymbolType.Stock or SymbolType.Etf or SymbolType.XStocks => AssetType.Stock,
        SymbolType.Commodity => AssetType.Commodity,
        SymbolType.Forex => AssetType.Other,
        _ => AssetType.Crypto
    };

    /// <summary>
    /// Status, delivery time and type of every linear symbol, read every few minutes, up to 1000 per page.
    /// A perpetual has delivery time 0 until a delisting is announced. Pre-market contracts (status
    /// PreLaunch: OPENAI, MOONSHOT, OURA) are left out of the list unless asked for by status, so they
    /// are read in a second pass: without them their type is unknown and their pairs fall apart.
    /// </summary>
    private Task<IReadOnlyDictionary<string, InstrumentStatus>?> GetInstrumentsAsync(CancellationToken cancellationToken) =>
        _instruments.GetAsync(Exchange, () => GetOptionalAsync("GetInstruments", async () =>
        {
            var states = new Dictionary<string, InstrumentStatus>(StringComparer.OrdinalIgnoreCase);
            foreach (var status in new SymbolStatus?[] { null, SymbolStatus.PreLaunch })
            {
                string? cursor = null;
                for (var page = 1; page <= 10; page++)
                {
                    var response = await _client.V5Api.ExchangeData.GetLinearInverseSymbolsAsync(
                        Category.Linear, status: status, limit: 1000, cursor: cursor, ct: cancellationToken);
                    EnsureSuccess(response);
                    var data = response.Data ?? throw new InvalidOperationException("Bybit returned no instruments.");
                    foreach (var item in data.List)
                        states[item.Name] = new InstrumentStatus(
                            !StoppedStatuses.Contains(item.Status),
                            InstrumentCatalogCache.AsDelisting(item.DeliveryTime is { } time ? AsUtc(time) : null),
                            ToAssetType(item.SymbolType));
                    cursor = data.NextPageCursor;
                    if (string.IsNullOrEmpty(cursor))
                        break;
                }
            }

            return states;
        }, cancellationToken), cancellationToken);
}
