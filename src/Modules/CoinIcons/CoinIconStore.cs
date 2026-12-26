using System.Collections.Concurrent;
using FundingMonitor.CoinIcons.CoinMarketCap;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FundingMonitor.CoinIcons;

/// <summary>
/// Coin icons from CoinMarketCap, kept on disk: every icon is downloaded once and served from the cache folder, so
/// the icons keep working when CoinMarketCap is unreachable. A request waits only for an icon that is not on disk
/// yet; an old one is served as it is and downloaded again in the background. After a failed download the icon is
/// asked for again in five minutes, an asset without an image the next day.
/// </summary>
public sealed class CoinIconStore
{
    internal static readonly TimeSpan IconLifetime = TimeSpan.FromDays(30);
    internal static readonly TimeSpan MissingIconRetryDelay = TimeSpan.FromDays(1);
    internal static readonly TimeSpan FailedDownloadRetryDelay = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Icons shipped with the module for TradFi tickers CoinMarketCap draws wrongly (FLY: only a token with another
    /// company's picture), with a placeholder (STXX, an ETF) or not at all (USDEX). Taken from Bybit 2026-12-25;
    /// copied to the output as BundledIcons/*.png.
    /// </summary>
    internal static readonly IReadOnlySet<string> BundledIcons = new HashSet<string>(StringComparer.Ordinal)
    {
        "FLY", "STXX", "USDEX"
    };

    private readonly TimeProvider _time;
    private readonly ILogger<CoinIconStore> _logger;
    private readonly Func<CoinMarketCapClient> _client;
    private readonly CoinIconFiles _files;
    private readonly CoinMarketCapMap _map;
    private readonly ConcurrentDictionary<int, Lazy<Task<string?>>> _downloads = new();
    private readonly ConcurrentDictionary<int, DateTimeOffset> _retryAt = new();

    public CoinIconStore(
        IHttpClientFactory httpClients,
        IOptions<CoinIconsOptions> options,
        TimeProvider time,
        ILogger<CoinIconStore> logger)
    {
        _time = time;
        _logger = logger;
        _client = () => new CoinMarketCapClient(httpClients.CreateClient(CoinMarketCapClient.HttpClientName));
        _files = new CoinIconFiles(options.Value.ResolveCacheDirectory(), time);
        _map = new CoinMarketCapMap(_client, _files, time, logger);
    }

    /// <summary>The map reload and the downloads running now, for tests.</summary>
    internal Task BackgroundWork =>
        Task.WhenAll(_downloads.Values.Select(download => (Task)download.Value).Append(_map.Reload));

    /// <summary>Path of the cached icon file, or null when the coin has no icon (or it cannot be fetched now).</summary>
    public async Task<string?> GetIconPathAsync(string coin, AssetType assetType, CancellationToken cancellationToken)
    {
        if (BundledIconPath(coin, assetType) is { } bundled)
            return bundled;

        var resolver = await _map.GetResolverAsync(cancellationToken);
        if (resolver?.Resolve(coin, assetType) is not { } id)
            return null;

        var file = new FileInfo(_files.IconPath(id));
        var saved = file.Exists ? file.FullName : null;
        var now = _time.GetUtcNow();
        if (saved is not null && now - file.LastWriteTimeUtc < IconLifetime)
            return saved;
        if (_retryAt.TryGetValue(id, out var retryAt) && now < retryAt)
            return saved;

        // One download per icon however many rows ask for it at once; a single aborted request does not cancel it.
        var download = _downloads.GetOrAdd(id, key => new Lazy<Task<string?>>(() => DownloadAsync(key))).Value;
        return saved ?? await download.WaitAsync(cancellationToken);
    }

    internal static string? BundledIconPath(string coin, AssetType assetType) =>
        assetType.IsTradFi() && BundledIcons.Contains(coin)
            ? Path.Combine(AppContext.BaseDirectory, "BundledIcons", coin + ".png")
            : null;

    /// <summary>Never throws: nobody may be waiting for the result.</summary>
    private async Task<string?> DownloadAsync(int id)
    {
        try
        {
            if (await _client().GetImageAsync(id, CancellationToken.None) is not { } image)
            {
                _retryAt[id] = _time.GetUtcNow() + MissingIconRetryDelay;
                return null;
            }

            var path = _files.IconPath(id);
            await _files.WriteAsync(path, image);
            _retryAt.TryRemove(id, out _);
            return path;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Failed to download CoinMarketCap icon {Id}", id);
            _retryAt[id] = _time.GetUtcNow() + FailedDownloadRetryDelay;
            return null;
        }
        finally
        {
            _downloads.TryRemove(id, out _);
        }
    }
}
