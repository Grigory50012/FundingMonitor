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
                var result = await _client.V5Api.ExchangeData.GetLinearInverseTickersAsync(
                    Category.Linear,
                    ct: token);
                EnsureSuccess(result);

                var data = result.Data
                           ?? throw new InvalidOperationException("Bybit returned no ticker data.");
                return data.List
                    .Where(item => ExchangeCatalog.IsValidSymbol(Exchange, item.Symbol))
                    .Select(item => CreateCurrentRate(
                        item.Symbol,
                        item.MarkPrice,
                        item.IndexPrice,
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
                        -item.FundingCap))
                    .ToArray();
            },
            cancellationToken);
}
