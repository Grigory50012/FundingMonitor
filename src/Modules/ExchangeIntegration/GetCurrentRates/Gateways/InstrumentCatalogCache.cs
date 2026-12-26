using System.Collections.Concurrent;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.ExchangeIntegration.Gateways;

/// <summary>
/// State of one exchange symbol from the exchange's instrument list. A symbol that is not trading
/// (settled, halted for a corporate event, not open yet) keeps a frozen price and gives a false spread.
/// DelistingOnUtc is the announced settlement time of a perpetual contract, null when none is announced.
/// AssetType is what the exchange says the contract tracks.
/// </summary>
internal readonly record struct InstrumentStatus(
    bool Trading,
    DateTimeOffset? DelistingOnUtc,
    AssetType AssetType = AssetType.Crypto);

/// <summary>
/// Instrument lists kept between collection cycles; the gateways themselves are created per cycle.
/// A list is large (Binance about 1 MB), so it is read again only after <see cref="RefreshInterval"/>:
/// that is how long a stopped contract may still show its frozen price. When a read fails, the last
/// list is reused for up to <see cref="MaxAge"/>; after that the catalog is unknown and no symbol is dropped or marked.
/// </summary>
internal sealed class InstrumentCatalogCache(TimeProvider timeProvider, ILogger<InstrumentCatalogCache> logger)
{
    internal static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(1);
    internal static readonly TimeSpan MaxAge = TimeSpan.FromHours(1);

    /// <summary>
    /// Binance gives perpetual contracts a delivery date in 2100 (4133404800000) until a delisting
    /// is announced; any earlier date is the announced settlement time.
    /// </summary>
    internal static readonly DateTimeOffset NoDeliveryFrom = new(2099, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly ConcurrentDictionary<ExchangeId, Catalog> _catalogs = new();
    private readonly ConcurrentDictionary<ExchangeId, SemaphoreSlim> _locks = new();

    /// <summary>
    /// The exchange's catalog by exchange symbol, read again when older than <see cref="RefreshInterval"/>;
    /// null when it is unknown. An empty read counts as failed and is not kept.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, InstrumentStatus>?> GetAsync(
        ExchangeId exchange,
        Func<Task<Dictionary<string, InstrumentStatus>>> fetch,
        CancellationToken cancellationToken)
    {
        var gate = _locks.GetOrAdd(exchange, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            var now = timeProvider.GetUtcNow();
            _catalogs.TryGetValue(exchange, out var cached);
            if (cached is not null && now - cached.FetchedOnUtc < RefreshInterval)
                return cached.Values;

            var fresh = await fetch();
            if (fresh.Count > 0)
            {
                _catalogs[exchange] = new Catalog(fresh, now);
                return fresh;
            }

            if (cached is not null && now - cached.FetchedOnUtc <= MaxAge)
            {
                logger.LogInformation("{Exchange} instruments reused from {FetchedOnUtc}", exchange.Value, cached.FetchedOnUtc);
                return cached.Values;
            }

            return null;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Settlement time when it is an announced delisting, not the far-future default.</summary>
    internal static DateTimeOffset? AsDelisting(DateTimeOffset? deliveryOnUtc) =>
        deliveryOnUtc is { } time && time.Year > 2000 && time < NoDeliveryFrom ? time : null;

    // A reference type, so a cycle never sees a half-written catalog.
    private sealed record Catalog(Dictionary<string, InstrumentStatus> Values, DateTimeOffset FetchedOnUtc);
}
