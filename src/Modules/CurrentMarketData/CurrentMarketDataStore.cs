using System.Collections.Concurrent;
using FundingMonitor.CurrentMarketData.CollectCurrentMarketData;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Options;

namespace FundingMonitor.CurrentMarketData;

/// <summary>
/// The latest quote of every pair, kept in memory: after a restart fresh quotes arrive within
/// seconds, so nothing here needs to survive one. Each exchange's quotes are one immutable map
/// replaced as a whole, so a reader always sees a consistent snapshot of an exchange without locks.
/// </summary>
internal sealed class CurrentMarketDataStore(
    TimeProvider timeProvider,
    IOptions<CurrentDataCollectionOptions> options)
{
    private readonly ConcurrentDictionary<ExchangeId, IReadOnlyDictionary<Symbol, CurrentRateSnapshot>> _exchanges = new();

    /// <summary>
    /// Stores a successful snapshot of one exchange. A pair missing from it keeps its last quote
    /// until that quote goes stale, so one incomplete response does not hide the pair.
    /// </summary>
    public void Store(ExchangeId exchange, IReadOnlyCollection<CurrentRateSnapshot> snapshots)
    {
        var cutoff = Cutoff();
        var quotes = new Dictionary<Symbol, CurrentRateSnapshot>();
        if (_exchanges.TryGetValue(exchange, out var previous))
        {
            foreach (var (symbol, quote) in previous)
                if (quote.ObservedOnUtc >= cutoff)
                    quotes[symbol] = quote;
        }
        foreach (var quote in snapshots)
            if (quote.Exchange == exchange)
                quotes[quote.Symbol] = quote;
        _exchanges[exchange] = quotes;
    }

    /// <summary>
    /// Quotes not older than <see cref="CurrentDataCollectionOptions.DeactivateMissingAfterMinutes"/>:
    /// an exchange that keeps failing drops out of every reader once its quotes go stale.
    /// </summary>
    public IEnumerable<CurrentRateSnapshot> GetFresh()
    {
        var cutoff = Cutoff();
        return _exchanges.Values
            .SelectMany(quotes => quotes.Values)
            .Where(quote => quote.ObservedOnUtc >= cutoff);
    }

    /// <summary>Whether any exchange has delivered a successful snapshot since the start.</summary>
    public bool HasReceivedQuotes => !_exchanges.IsEmpty;

    /// <summary>Exchanges that have at least one fresh quote.</summary>
    public IReadOnlySet<ExchangeId> FreshExchanges()
    {
        var cutoff = Cutoff();
        return _exchanges
            .Where(entry => entry.Value.Values.Any(quote => quote.ObservedOnUtc >= cutoff))
            .Select(entry => entry.Key)
            .ToHashSet();
    }

    /// <summary>Forgets every quote; integration tests start each test from an empty store.</summary>
    internal void Clear() => _exchanges.Clear();

    private DateTimeOffset Cutoff() =>
        timeProvider.GetUtcNow().AddMinutes(-options.Value.DeactivateMissingAfterMinutes);
}
