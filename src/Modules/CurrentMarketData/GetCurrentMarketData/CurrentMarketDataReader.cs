using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.CurrentMarketData.GetCurrentMarketData;

internal sealed class CurrentMarketDataReader(CurrentMarketDataStore store) : ICurrentMarketDataModule
{
    public Task<IReadOnlyList<CurrentMarketDataView>> GetCurrentMarketDataAsync(
        CurrentMarketDataQuery query,
        CancellationToken cancellationToken)
    {
        var quotes = store.GetFresh();
        if (query.Exchanges is { Count: > 0 } exchanges)
            quotes = quotes.Where(quote => exchanges.Contains(quote.Exchange));

        if (!string.IsNullOrWhiteSpace(query.Symbol))
        {
            // The filter is the base asset (BTC), not the pair (BTC-USDT).
            var baseAsset = query.Symbol.Trim().ToUpperInvariant();
            quotes = quotes.Where(quote => BaseAsset(quote.Symbol) == baseAsset);
        }

        IReadOnlyList<CurrentMarketDataView> views = quotes
            .OrderBy(quote => quote.Symbol.Value, StringComparer.Ordinal)
            .ThenBy(quote => quote.Exchange.Value, StringComparer.Ordinal)
            .Select(ToView)
            .ToArray();
        return Task.FromResult(views);
    }

    private static string BaseAsset(Symbol symbol) => symbol.Value[..symbol.Value.IndexOf('-')];

    internal static CurrentMarketDataView ToView(CurrentRateSnapshot quote) => new(
        quote.Exchange,
        quote.Symbol,
        quote.MarkPrice,
        quote.FundingRate,
        quote.FundingIntervalHours,
        quote.NextFundingTime,
        quote.ObservedOnUtc,
        // Stale quotes are never returned, so every quote a reader sees is active.
        IsActive: true,
        // A rate without a known interval cannot be annualized; 0 keeps the contract non-nullable.
        quote.FundingRate is { } rate && quote.FundingIntervalHours is > 0 and int hours
            ? FundingApr.Calculate(rate, hours)
            : 0m,
        quote.BidPrice,
        quote.AskPrice,
        quote.Volume24hUsd,
        quote.OpenInterestUsd,
        quote.FundingRateCap,
        quote.FundingRateFloor);
}
