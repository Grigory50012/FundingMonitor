using FundingMonitor.Arbitrage.FundingHistory;
using FundingMonitor.Arbitrage.GetFundingArbitrage;
using FundingMonitor.Arbitrage.GetFuturesArbitrage;
using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Options;

namespace FundingMonitor.Arbitrage;

/// <summary>
/// Everything the arbitrage endpoints show, computed without user filters for one version of the quotes
/// and of the funding history. Funding and futures opportunities are already sorted as the tables show them.
/// </summary>
internal sealed record ArbitrageSnapshot(
    ArbitrageSnapshotVersion Version,
    IReadOnlyList<ArbitragePair> Pairs,
    IReadOnlyList<string> Coins,
    IReadOnlyList<FundingArbitrageEntry> Funding,
    IReadOnlyList<FuturesArbitrageEntry> Futures);

/// <param name="Quotes">Number of quotes and the latest observation of each exchange.</param>
internal readonly record struct ArbitrageSnapshotVersion(string Quotes, FundingHistory.FundingHistory History);

/// <summary>
/// Keeps the last snapshot and rebuilds it only when the quotes or the history change, so the work
/// grows with quote updates (each exchange every few seconds), not with requests (ADR 0016).
/// </summary>
internal sealed class ArbitrageSnapshotCache(
    IOptions<FundingArbitrageOptions> options,
    FundingHistoryCache history,
    TimeProvider timeProvider)
{
    private readonly SemaphoreSlim _rebuild = new(1, 1);
    private volatile ArbitrageSnapshot? _snapshot;

    public async Task<ArbitrageSnapshot> GetAsync(
        IReadOnlyList<CurrentMarketDataView> quotes,
        CancellationToken cancellationToken)
    {
        var version = new ArbitrageSnapshotVersion(QuotesVersion(quotes), history.Current);
        if (_snapshot is { } cached && cached.Version == version)
            return cached;

        // Requests that see the same new quotes wait for one rebuild instead of each doing it.
        await _rebuild.WaitAsync(cancellationToken);
        try
        {
            if (_snapshot is { } rebuilt && rebuilt.Version == version)
                return rebuilt;

            var snapshot = Build(quotes, version, timeProvider.GetUtcNow());
            _snapshot = snapshot;
            return snapshot;
        }
        finally
        {
            _rebuild.Release();
        }
    }

    /// <summary>
    /// A new successful poll moves the latest observation of its exchange; a quote that goes stale
    /// changes the count. Both change the version, so the snapshot never outlives the quotes it shows.
    /// </summary>
    private static string QuotesVersion(IReadOnlyList<CurrentMarketDataView> quotes) =>
        string.Join(';', quotes
            .GroupBy(quote => quote.Exchange.Value, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => $"{group.Key}:{group.Count()}:{group.Max(quote => quote.LastSeenOnUtc).UtcTicks}"));

    private ArbitrageSnapshot Build(
        IReadOnlyList<CurrentMarketDataView> quotes,
        ArbitrageSnapshotVersion version,
        DateTimeOffset now)
    {
        // A payment that has just passed is shown as the next one until the exchange catches up.
        var upcoming = quotes.Select(quote => FundingArbitrageOpportunity.OnUpcomingPayment(quote, now)).ToArray();
        var pairs = BuildPairs(upcoming, options.Value.MaxPriceRatio);
        return new ArbitrageSnapshot(
            version,
            pairs,
            pairs.Select(pair => pair.Coin.Value).Distinct().Order(StringComparer.Ordinal).ToArray(),
            GetFundingArbitrageHandler.Build(pairs, version.History, now),
            GetFuturesArbitrageHandler.Build(pairs));
    }

    private static IReadOnlyList<ArbitragePair> BuildPairs(
        IReadOnlyList<CurrentMarketDataView> current,
        decimal maxPriceRatio)
    {
        // The reader already drops quotes not seen within DeactivateMissingAfterMinutes.
        var eligible = current
            .Where(rate => rate is { BidPrice: > 0m, AskPrice: > 0m } && rate.BidPrice <= rate.AskPrice)
            .OrderBy(rate => rate.Symbol.Value, StringComparer.Ordinal)
            .ThenBy(rate => rate.Exchange.Value, StringComparer.Ordinal);

        var pairs = new List<ArbitragePair>();
        // One coin may be named differently: 1000PEPE on Binance, PEPE on OKX, PUMPFUN on Bybit. One name may
        // also be a coin on one exchange and a stock on another (BB, C, CVX): legs pair within one class only.
        // The price check below stays for the rest: coins sharing a ticker, a wrong multiplier, an unknown label.
        foreach (var group in eligible.GroupBy(rate => (ArbitragePair.Resolve(rate).Coin, rate.AssetType.IsTradFi())))
        {
            var quotes = group.OrderBy(rate => rate.Exchange.Value, StringComparer.Ordinal)
                .ThenBy(rate => rate.Symbol.Value, StringComparer.Ordinal).ToArray();
            for (var first = 0; first < quotes.Length; first++)
            for (var second = first + 1; second < quotes.Length; second++)
            {
                if (quotes[first].Exchange == quotes[second].Exchange)
                    continue;
                var pair = new ArbitragePair(quotes[first], quotes[second]);
                if (PriceRatio(pair) <= maxPriceRatio)
                    pairs.Add(pair);
            }
        }

        return pairs.AsReadOnly();
    }

    private static decimal PriceRatio(ArbitragePair pair)
    {
        var a = pair.PerCoin(pair.A, (pair.A.BidPrice!.Value + pair.A.AskPrice!.Value) / 2m);
        var b = pair.PerCoin(pair.B, (pair.B.BidPrice!.Value + pair.B.AskPrice!.Value) / 2m);
        return Math.Max(a, b) / Math.Min(a, b);
    }
}
