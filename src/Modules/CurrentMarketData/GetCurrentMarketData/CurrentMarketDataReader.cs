using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.CurrentMarketData.GetCurrentMarketData;

internal sealed class CurrentMarketDataReader(CurrentMarketDataStore store) : ICurrentMarketDataModule
{
    public Task<IReadOnlyList<CurrentMarketDataView>> GetCurrentMarketDataAsync(CancellationToken cancellationToken)
    {
        // Stale quotes are never returned: the store drops them by DeactivateMissingAfterMinutes.
        IReadOnlyList<CurrentMarketDataView> views = store.GetFresh()
            .OrderBy(quote => quote.Symbol.Value, StringComparer.Ordinal)
            .ThenBy(quote => quote.Exchange.Value, StringComparer.Ordinal)
            .Select(ToView)
            .ToArray();
        return Task.FromResult(views);
    }

    internal static CurrentMarketDataView ToView(CurrentRateSnapshot quote) => new(
        quote.Exchange,
        quote.Symbol,
        quote.MarkPrice,
        quote.FundingRate,
        quote.FundingIntervalHours,
        quote.NextFundingTime,
        quote.ObservedOnUtc,
        // A rate without a known interval cannot be annualized; 0 keeps the contract non-nullable.
        quote.FundingRate is { } rate && quote.FundingIntervalHours is > 0 and int hours
            ? FundingApr.Calculate(rate, hours)
            : 0m,
        quote.BidPrice,
        quote.AskPrice,
        quote.Volume24hUsd,
        quote.OpenInterestUsd,
        quote.FundingRateCap,
        quote.FundingRateFloor,
        quote.DelistingOnUtc,
        quote.AssetType,
        quote.FundingRateHeld);
}
