using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.ExchangeIntegration.Gateways;

/// <summary>
/// Binance gives open interest one symbol per request, so it cannot be read with the other
/// current data every cycle. This cache refreshes a batch of the oldest symbols in the
/// background and keeps the last value (in coins) for each one.
/// </summary>
internal sealed class BinanceOpenInterestCache(TimeProvider timeProvider, ILogger<BinanceOpenInterestCache> logger)
{
    /// <summary>Symbols refreshed per cycle: about 240 requests a minute at weight 1 with 10-second cycles.</summary>
    internal const int BatchSize = 40;
    private const int Parallelism = 4;

    private readonly ConcurrentDictionary<string, (decimal Coins, DateTimeOffset UpdatedOnUtc)> _values =
        new(StringComparer.OrdinalIgnoreCase);
    private int _refreshing;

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

    internal IReadOnlyList<string> SelectBatch(IEnumerable<string> symbols) =>
        symbols
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(symbol => _values.TryGetValue(symbol, out var value) ? value.UpdatedOnUtc : DateTimeOffset.MinValue)
            .ThenBy(symbol => symbol, StringComparer.OrdinalIgnoreCase)
            .Take(BatchSize)
            .ToArray();
}
