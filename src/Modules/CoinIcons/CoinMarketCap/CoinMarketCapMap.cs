using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.CoinIcons.CoinMarketCap;

/// <summary>
/// The CoinMarketCap asset map (ticker → id), reloaded once a day and saved next to the icons. A map of any age is
/// used at once and reloaded in the background: assets keep their ids, and a reload takes seconds. Only the very
/// first load, with nothing saved, is waited for. A failed load is retried no sooner than in five minutes.
/// </summary>
internal sealed class CoinMarketCapMap(
    Func<CoinMarketCapClient> client,
    CoinIconFiles files,
    TimeProvider time,
    ILogger logger)
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromDays(1);
    internal static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(5);

    private readonly Lock _gate = new();
    private LoadedMap? _loaded;
    private DateTimeOffset _retryAt = DateTimeOffset.MinValue;
    private Task? _reload;

    /// <summary>The running reload, for tests; completed when there is none.</summary>
    internal Task Reload
    {
        get { lock (_gate) return _reload ?? Task.CompletedTask; }
    }

    /// <summary>Null when there is no map: CoinMarketCap has not answered yet and nothing is saved.</summary>
    public async Task<CoinIconResolver?> GetResolverAsync(CancellationToken cancellationToken)
    {
        Task? reload;
        lock (_gate)
        {
            _loaded ??= ReadSaved();
            var now = time.GetUtcNow();
            if (_loaded is not null && now - _loaded.LoadedAt < Lifetime)
                return _loaded.Resolver;

            // Not tied to a request: a page left before the map is loaded does not cancel it for the others.
            if (_reload is null && now >= _retryAt)
                _reload = Task.Run(ReloadAsync, CancellationToken.None);
            if (_loaded is not null)
                return _loaded.Resolver;
            reload = _reload;
        }

        if (reload is not null)
            await reload.WaitAsync(cancellationToken);
        lock (_gate)
            return _loaded?.Resolver;
    }

    private async Task ReloadAsync()
    {
        LoadedMap? loaded = null;
        try
        {
            var listings = await client().GetListingsAsync(untracked: false, CancellationToken.None);
            if (listings.Count == 0)
                throw new InvalidDataException("CoinMarketCap returned an empty map");
            listings = [..listings, ..await GetUntrackedAsync()];
            loaded = new LoadedMap(new CoinIconResolver(listings), time.GetUtcNow());
            await SaveAsync(listings);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Failed to load the CoinMarketCap map; coin icons use the saved map");
        }
        finally
        {
            lock (_gate)
            {
                if (loaded is not null)
                    _loaded = loaded;
                else
                    _retryAt = time.GetUtcNow() + RetryDelay;
                _reload = null;
            }
        }
    }

    /// <summary>
    /// Untracked assets add TradFi perpetuals the active map lacks (CGNX, RBLX). Optional: without them the map is
    /// still usable, so a failure here only costs those icons until the next day.
    /// </summary>
    private async Task<IReadOnlyList<CoinMarketCapListing>> GetUntrackedAsync()
    {
        try
        {
            return await client().GetListingsAsync(untracked: true, CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Failed to load untracked CoinMarketCap assets; TradFi icons may be missing");
            return [];
        }
    }

    /// <summary>A map that cannot be saved still works until a restart.</summary>
    private async Task SaveAsync(IReadOnlyList<CoinMarketCapListing> listings)
    {
        try
        {
            await files.WriteAsync(files.MapPath, JsonSerializer.SerializeToUtf8Bytes(listings));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Failed to save the CoinMarketCap map {Path}", files.MapPath);
        }
    }

    private LoadedMap? ReadSaved()
    {
        try
        {
            if (!File.Exists(files.MapPath))
                return null;
            var listings = JsonSerializer.Deserialize<List<CoinMarketCapListing>>(File.ReadAllBytes(files.MapPath));
            return listings is { Count: > 0 }
                ? new LoadedMap(new CoinIconResolver(listings), File.GetLastWriteTimeUtc(files.MapPath))
                : null;
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Failed to read the saved CoinMarketCap map {Path}", files.MapPath);
            return null;
        }
    }

    private sealed record LoadedMap(CoinIconResolver Resolver, DateTimeOffset LoadedAt);
}
