using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.ExchangeIntegration.Gateways;

/// <summary>Funding interval and rate limits of one symbol, from the fundingInfo request.</summary>
internal readonly record struct BinanceFundingInfo(int IntervalHours, decimal? Cap, decimal? Floor);

/// <summary>
/// Binance data kept between collection cycles; the gateway itself is created per cycle.
/// <list type="bullet">
/// <item>Liquidity is too heavy to read every cycle (request weight limit 2400 a minute per IP).
/// Open interest comes one symbol per request: a batch of the oldest symbols is refreshed in the
/// background and the last value (in coins) is kept. The 24h volume of all symbols costs weight 40,
/// so it is read at most once a minute.</item>
/// <item>Funding intervals are read every cycle, but the last successful read is reused for up to
/// <see cref="FundingInfoMaxAge"/> when a request fails: without intervals every pair would be
/// dropped from the cycle.</item>
/// </list>
/// </summary>
internal sealed class BinanceMarketDataCache(TimeProvider timeProvider, ILogger<BinanceMarketDataCache> logger)
{
    /// <summary>Symbols refreshed per cycle: weight 20, about 400 a minute with 3-second cycles.</summary>
    internal const int BatchSize = 20;
    internal static readonly TimeSpan VolumeMaxAge = TimeSpan.FromMinutes(1);
    internal static readonly TimeSpan FundingInfoMaxAge = TimeSpan.FromHours(1);
    private const int Parallelism = 4;

    private readonly ConcurrentDictionary<string, (decimal? Coins, DateTimeOffset TriedOnUtc)> _values =
        new(StringComparer.OrdinalIgnoreCase);
    private int _refreshing;
    private readonly SemaphoreSlim _volumeLock = new(1, 1);
    private (Dictionary<string, decimal> Values, DateTimeOffset FetchedOnUtc)? _volumes;
    private FundingInfoSnapshot? _fundingInfo;

    /// <summary>Last known open interest in coins, or null when the symbol was not read yet.</summary>
    public decimal? Get(string symbol) => _values.TryGetValue(symbol, out var value) ? value.Coins : null;

    /// <summary>
    /// Starts refreshing the symbols never read or read longest ago, unless a refresh is already running.
    /// Does not wait for it: the values appear in later cycles. A symbol that failed keeps its last value and
    /// goes to the end of the queue like the others, so failing symbols do not hold up the rest.
    /// </summary>
    public void StartRefresh(IEnumerable<string> symbols, Func<string, CancellationToken, Task<decimal>> fetch)
    {
        if (Interlocked.CompareExchange(ref _refreshing, 1, 0) != 0)
            return;

        _ = Task.Run(async () =>
        {
            var failures = new ConcurrentQueue<Exception>();
            try
            {
                var batch = SelectBatch(symbols);
                using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
                await Parallel.ForEachAsync(
                    batch,
                    new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = timeout.Token },
                    async (symbol, token) =>
                    {
                        var coins = Get(symbol);
                        try
                        {
                            coins = await fetch(symbol, token);
                        }
                        catch (Exception exception) when (!token.IsCancellationRequested)
                        {
                            failures.Enqueue(exception);
                        }
                        _values[symbol] = (coins, timeProvider.GetUtcNow());
                    });
                if (failures.TryPeek(out var first))
                    logger.LogWarning(
                        "Binance open interest failed for {Failed} of {Symbols} symbols: {Reason}",
                        failures.Count, batch.Count, ExchangeFailure.From(first, _ => false).Reason);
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

    /// <summary>
    /// Keeps a successful read of funding intervals and returns it; for a failed (empty) read returns
    /// the last kept one while it is younger than <see cref="FundingInfoMaxAge"/>.
    /// </summary>
    public Dictionary<string, BinanceFundingInfo> RememberFundingInfo(Dictionary<string, BinanceFundingInfo> fresh)
    {
        var now = timeProvider.GetUtcNow();
        if (fresh.Count > 0)
        {
            _fundingInfo = new FundingInfoSnapshot(fresh, now);
            return fresh;
        }

        if (_fundingInfo is { } cached && now - cached.FetchedOnUtc <= FundingInfoMaxAge)
        {
            logger.LogInformation("Binance funding intervals reused from {FetchedOnUtc}", cached.FetchedOnUtc);
            return cached.Values;
        }

        return fresh;
    }

    internal IReadOnlyList<string> SelectBatch(IEnumerable<string> symbols) =>
        symbols
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(symbol => _values.TryGetValue(symbol, out var value) ? value.TriedOnUtc : DateTimeOffset.MinValue)
            .ThenBy(symbol => symbol, StringComparer.OrdinalIgnoreCase)
            .Take(BatchSize)
            .ToArray();

    // A reference type, so a cycle never sees a half-written snapshot.
    private sealed record FundingInfoSnapshot(Dictionary<string, BinanceFundingInfo> Values, DateTimeOffset FetchedOnUtc);
}
