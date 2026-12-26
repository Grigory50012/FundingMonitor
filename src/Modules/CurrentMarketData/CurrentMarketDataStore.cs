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
    /// until that quote goes stale, so one incomplete response does not hide the pair. Only a contract the
    /// exchange no longer lists as trading is removed at once: its price is frozen and gives a false spread.
    /// </summary>
    public void Store(
        ExchangeId exchange,
        IReadOnlyCollection<CurrentRateSnapshot> snapshots,
        IReadOnlySet<Symbol>? tradingSymbols = null)
    {
        var cutoff = Cutoff();
        var quotes = new Dictionary<Symbol, CurrentRateSnapshot>();
        if (_exchanges.TryGetValue(exchange, out var previous))
        {
            foreach (var (symbol, quote) in previous)
                if (quote.ObservedOnUtc >= cutoff && tradingSymbols?.Contains(symbol) != false)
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

    private DateTimeOffset Cutoff() =>
        timeProvider.GetUtcNow().AddMinutes(-options.Value.DeactivateMissingAfterMinutes);
}
