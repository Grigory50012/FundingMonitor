using System.Collections.Concurrent;
using System.Text.Json;
using FundingMonitor.CoinIcons.CoinMarketCap;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FundingMonitor.CoinIcons;

/// <summary>
/// Coin icons from CoinMarketCap, kept on disk: every icon is downloaded once and served from the cache folder.
/// The asset map (ticker → id) is reloaded once a day and saved next to the icons, so the icons keep working when
/// CoinMarketCap is unreachable. A failed map load is retried no sooner than in five minutes, and an asset without
/// an image is asked again only the next day, so the table never waits on CoinMarketCap twice for one answer.
/// </summary>
public sealed class CoinIconStore
{
    internal static readonly TimeSpan MapLifetime = TimeSpan.FromDays(1);
    internal static readonly TimeSpan MapRetryDelay = TimeSpan.FromMinutes(5);
    internal static readonly TimeSpan IconLifetime = TimeSpan.FromDays(30);
    internal static readonly TimeSpan MissingIconRetryDelay = TimeSpan.FromDays(1);
    /// <summary>Versioned: v2 adds untracked assets, so a map saved without them is not reused.</summary>
    private const string MapFileName = "coinmarketcap-map-v2.json";

    private readonly IHttpClientFactory _httpClients;
    private readonly TimeProvider _time;
    private readonly ILogger<CoinIconStore> _logger;
    private readonly string _directory;
    private readonly SemaphoreSlim _mapLock = new(1, 1);
    private readonly ConcurrentDictionary<int, Lazy<Task<string?>>> _downloads = new();
    private readonly ConcurrentDictionary<int, DateTimeOffset> _missingIcons = new();
    private CoinIconResolver? _resolver;
    private DateTimeOffset _mapLoadedAt;
    private DateTimeOffset _mapFailedAt = DateTimeOffset.MinValue;

    public CoinIconStore(
        IHttpClientFactory httpClients,
        IOptions<CoinIconsOptions> options,
        TimeProvider time,
        ILogger<CoinIconStore> logger)
    {
        _httpClients = httpClients;
        _time = time;
        _logger = logger;
        _directory = options.Value.ResolveCacheDirectory();
    }

    /// <summary>Path of the cached icon file, or null when the coin has no icon (or it cannot be fetched now).</summary>
    public async Task<string?> GetIconPathAsync(string coin, AssetType assetType, CancellationToken cancellationToken)
    {
        if (BundledIconPath(coin, assetType) is { } bundled)
            return bundled;

        var resolver = await GetResolverAsync(cancellationToken);
        if (resolver?.Resolve(coin, assetType) is not { } id)
            return null;

        var path = IconPath(id);
        var file = new FileInfo(path);
        var now = _time.GetUtcNow();
        if (file.Exists && now - file.LastWriteTimeUtc < IconLifetime)
            return path;
        if (_missingIcons.TryGetValue(id, out var missingSince) && now - missingSince < MissingIconRetryDelay)
            return file.Exists ? path : null;

        // One download per icon however many rows ask for it at once; a single aborted request does not cancel it.
        var download = _downloads.GetOrAdd(id, key => new Lazy<Task<string?>>(() => DownloadAsync(key)));
        try
        {
            return await download.Value.WaitAsync(cancellationToken);
        }
        finally
        {
            if (download.Value.IsCompleted)
                _downloads.TryRemove(new KeyValuePair<int, Lazy<Task<string?>>>(id, download));
        }
    }

    private async Task<string?> DownloadAsync(int id)
    {
        var path = IconPath(id);
        try
        {
            var image = await Client().GetImageAsync(id, CancellationToken.None);
            if (image is null)
            {
                _missingIcons[id] = _time.GetUtcNow();
                return File.Exists(path) ? path : null;
            }

            await WriteAtomicallyAsync(path, image);
            _missingIcons.TryRemove(id, out _);
            return path;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException)
        {
            _logger.LogWarning(exception, "Failed to download CoinMarketCap icon {Id}", id);
            return File.Exists(path) ? path : null;
        }
    }

    private async Task<CoinIconResolver?> GetResolverAsync(CancellationToken cancellationToken)
    {
        if (_resolver is { } current && _time.GetUtcNow() - _mapLoadedAt < MapLifetime)
            return current;

        await _mapLock.WaitAsync(cancellationToken);
        try
        {
            var now = _time.GetUtcNow();
            if (_resolver is { } loaded && now - _mapLoadedAt < MapLifetime)
                return loaded;

            if (_resolver is null && ReadSavedMap() is { } saved && now - saved.SavedAt < MapLifetime)
                return Use(saved.Listings, saved.SavedAt);
            if (now - _mapFailedAt < MapRetryDelay)
                return _resolver;

            try
            {
                var listings = await Client().GetListingsAsync(untracked: false, cancellationToken);
                if (listings.Count == 0)
                    throw new InvalidDataException("CoinMarketCap returned an empty map");
                listings = [..listings, ..await GetUntrackedAsync(cancellationToken)];
                await SaveMapAsync(listings);
                return Use(listings, now);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested &&
                                              exception is HttpRequestException or TaskCanceledException
                                                  or InvalidDataException or JsonException or IOException)
            {
                _logger.LogWarning(exception, "Failed to load the CoinMarketCap map; coin icons use the saved map");
                _mapFailedAt = now;
                // An old saved map is still far better than letters: assets keep their ids.
                if (_resolver is null && ReadSavedMap() is { } stale)
                    Use(stale.Listings, stale.SavedAt);
                return _resolver;
            }
        }
        finally
        {
            _mapLock.Release();
        }
    }

    /// <summary>
    /// Icons shipped with the module for TradFi tickers CoinMarketCap draws wrongly (FLY: only a token with another
    /// company's picture), with a placeholder (STXX, an ETF) or not at all (USDEX). Taken from Bybit 2026-12-25; copied to the output as BundledIcons/*.png.
    /// </summary>
    internal static readonly IReadOnlySet<string> BundledIcons = new HashSet<string>(StringComparer.Ordinal)
    {
        "FLY", "STXX", "USDEX"
    };

    internal static string? BundledIconPath(string coin, AssetType assetType) =>
        assetType.IsTradFi() && BundledIcons.Contains(coin)
            ? Path.Combine(AppContext.BaseDirectory, "BundledIcons", coin + ".png")
            : null;

    /// <summary>
    /// Untracked assets add TradFi perpetuals the active map lacks (CGNX, RBLX). Optional: without them the map is
    /// still usable, so a failure here only costs those icons until the next day.
    /// </summary>
    private async Task<IReadOnlyList<CoinMarketCapListing>> GetUntrackedAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await Client().GetListingsAsync(untracked: true, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested &&
                                          exception is HttpRequestException or TaskCanceledException
                                              or InvalidDataException or JsonException)
        {
            _logger.LogWarning(exception, "Failed to load untracked CoinMarketCap assets; TradFi icons may be missing");
            return [];
        }
    }

    private CoinIconResolver Use(IReadOnlyList<CoinMarketCapListing> listings, DateTimeOffset loadedAt)
    {
        _resolver = new CoinIconResolver(listings);
        _mapLoadedAt = loadedAt;
        return _resolver;
    }

    private (IReadOnlyList<CoinMarketCapListing> Listings, DateTimeOffset SavedAt)? ReadSavedMap()
    {
        var path = Path.Combine(_directory, MapFileName);
        try
        {
            if (!File.Exists(path))
                return null;
            var listings = JsonSerializer.Deserialize<List<CoinMarketCapListing>>(File.ReadAllBytes(path));
            return listings is { Count: > 0 } ? (listings, new DateTimeOffset(File.GetLastWriteTimeUtc(path))) : null;
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            _logger.LogWarning(exception, "Failed to read the saved CoinMarketCap map {Path}", path);
            return null;
        }
    }

    private Task SaveMapAsync(IReadOnlyList<CoinMarketCapListing> listings) =>
        WriteAtomicallyAsync(Path.Combine(_directory, MapFileName), JsonSerializer.SerializeToUtf8Bytes(listings));

    private async Task WriteAtomicallyAsync(string path, byte[] content)
    {
        Directory.CreateDirectory(_directory);
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        await File.WriteAllBytesAsync(temporary, content);
        File.Move(temporary, path, overwrite: true);
        File.SetLastWriteTimeUtc(path, _time.GetUtcNow().UtcDateTime);
    }

    private string IconPath(int id) => Path.Combine(_directory, $"{id}.png");

    private CoinMarketCapClient Client() => new(_httpClients.CreateClient(CoinMarketCapClient.HttpClientName));
}
