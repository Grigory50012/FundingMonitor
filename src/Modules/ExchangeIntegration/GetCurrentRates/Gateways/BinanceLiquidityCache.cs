using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.ExchangeIntegration.Gateways;

/// <summary>
/// Binance liquidity data that is too heavy to read every 5-second cycle (request weight limit
/// 2400 a minute per IP). Open interest comes one symbol per request: a batch of the oldest
/// symbols is refreshed in the background and the last value (in coins) is kept. The 24h volume
/// of all symbols costs weight 40, so it is read at most once a minute.
/// </summary>
internal sealed class BinanceLiquidityCache(TimeProvider timeProvider, ILogger<BinanceLiquidityCache> logger)
{
    /// <summary>Symbols refreshed per cycle: weight 20, about 240 a minute with 5-second cycles.</summary>
    internal const int BatchSize = 20;
    internal static readonly TimeSpan VolumeMaxAge = TimeSpan.FromMinutes(1);
    private const int Parallelism = 4;

    private readonly ConcurrentDictionary<string, (decimal Coins, DateTimeOffset UpdatedOnUtc)> _values =
        new(StringComparer.OrdinalIgnoreCase);
    private int _refreshing;
    private readonly SemaphoreSlim _volumeLock = new(1, 1);
    private (Dictionary<string, decimal> Values, DateTimeOffset FetchedOnUtc)? _volumes;

    /// <summary>Last known open interest in coins, or null when the symbol was not read yet.</summary>
    public decimal? Get(string symbol) => _values.TryGetValue(symbol, out var value) ? value.Coins : null;

    /// <summary>
    /// Starts refreshing the symbols never read or read longest ago, unless a refresh is already running.
    /// Does not wait for it: the values appear in later cycles.
    /// </summary>
    public void StartRefresh(IEnumerable<string> symbols, Func<string, CancellationToken, Task<decimal?>> fetch)
    {
        if (Interlocked.CompareExchange(ref _refreshing, 1, 0) != 0)
            return;

        var batch = SelectBatch(symbols);
        _ = Task.Run(async () =>
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
                await Parallel.ForEachAsync(
                    batch,
                    new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = timeout.Token },
                    async (symbol, token) =>
                    {
                        if (await fetch(symbol, token) is { } coins)
                            _values[symbol] = (coins, timeProvider.GetUtcNow());
                    });
            }
            catch (Exception exception)
            {
                logger.LogWarning("Binance open-interest refresh failed: {Reason}", exception.Message);
            }
            finally
            {
                Volatile.Write(ref _refreshing, 0);
            }
        });
    }

    /// <summary>
    /// 24h volumes, read again only when the last read is older than <see cref="VolumeMaxAge"/>.
    /// An empty result (a failed request) is not kept, so the next cycle retries.
    /// </summary>
    public async Task<Dictionary<string, decimal>> GetVolumesAsync(
        Func<Task<Dictionary<string, decimal>>> fetch,
        CancellationToken cancellationToken)
    {
        await _volumeLock.WaitAsync(cancellationToken);
        try
        {
            var now = timeProvider.GetUtcNow();
            if (_volumes is { } cached && now - cached.FetchedOnUtc < VolumeMaxAge)
                return cached.Values;

            var values = await fetch();
            if (values.Count > 0)
                _volumes = (values, now);
            return values;
        }
        finally
        {
            _volumeLock.Release();
        }
    }

    internal IReadOnlyList<string> SelectBatch(IEnumerable<string> symbols) =>
        symbols
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(symbol => _values.TryGetValue(symbol, out var value) ? value.UpdatedOnUtc : DateTimeOffset.MinValue)
            .ThenBy(symbol => symbol, StringComparer.OrdinalIgnoreCase)
            .Take(BatchSize)
            .ToArray();
}
