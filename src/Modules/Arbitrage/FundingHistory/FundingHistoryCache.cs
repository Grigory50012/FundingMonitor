using System.Diagnostics;
using FundingMonitor.HistoricalRates.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.Arbitrage.FundingHistory;

/// <summary>Funding payments of every contract for the last days, by exchange symbol, oldest first.</summary>
internal sealed class FundingHistory(IReadOnlyDictionary<(ExchangeId, Symbol), FundingPoint[]> payments)
{
    public static FundingHistory Empty { get; } = new(new Dictionary<(ExchangeId, Symbol), FundingPoint[]>());

    public IReadOnlyDictionary<(ExchangeId, Symbol), FundingPoint[]> Payments { get; } = payments;
}

/// <summary>
/// The last loaded <see cref="FundingHistory"/>. <see cref="FundingHistoryRefreshService"/> checks
/// once a minute whether payments have changed, which happens a few minutes an hour, and reloads them,
/// so requests never wait for the database (ADR 0016).
/// </summary>
internal sealed class FundingHistoryCache(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<FundingHistoryCache> logger)
{
    internal static readonly TimeSpan ReloadInterval = TimeSpan.FromMinutes(1);
    // A day more than the longest window, so the payment before the window is known.
    private static readonly TimeSpan Depth = TimeSpan.FromDays(HistoricalSpreadCalculator.MaxDays + 1);

    private volatile FundingHistory _current = FundingHistory.Empty;
    /// <summary>Version of the loaded payments; null before the first load and after a failed one.</summary>
    private long? _loadedVersion;

    /// <summary>A new instance after every successful load: the arbitrage snapshot compares it by reference.</summary>
    public FundingHistory Current => _current;

    public async Task ReloadAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var module = scope.ServiceProvider.GetRequiredService<IHistoricalRatesModule>();
            var version = module.Version;
            if (_loadedVersion == version)
                return;

            var started = Stopwatch.GetTimestamp();
            var now = timeProvider.GetUtcNow();
            var payments = await module.GetPaymentsAsync(now - Depth, now, cancellationToken);
            // One-off rates for corporate events are not funding: a single dividend of −11% would
            // swamp a week of APR and positive days.
            _current = new FundingHistory(payments
                .Where(payment => !payment.IsSpecial)
                .GroupBy(payment => (payment.Exchange, payment.Symbol))
                .ToDictionary(
                    group => group.Key,
                    group => group.Select(payment => new FundingPoint(payment.FundingTime, payment.FundingRate))
                        .OrderBy(point => point.Time)
                        .ToArray()));
            // The first load and a recovery are worth seeing; ordinary reloads are not.
            logger.Log(_loadedVersion is null ? LogLevel.Information : LogLevel.Debug,
                "Funding history for statistics loaded: {Payments} payments of {Contracts} contracts in {DurationMs} ms",
                payments.Count, _current.Payments.Count, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            _loadedVersion = version;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Keep serving the previous data; the table works without history. The next check loads it again.
            _loadedVersion = null;
            logger.LogWarning(exception, "Failed to load funding history for arbitrage statistics");
        }
    }
}
