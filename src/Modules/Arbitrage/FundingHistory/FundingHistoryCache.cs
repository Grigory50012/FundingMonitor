using FundingMonitor.HistoricalRates.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.Arbitrage.FundingHistory;

/// <summary>
/// Funding payments of every contract for the last days, kept in memory and
/// reloaded at most once a minute: the arbitrage endpoint is polled every few
/// seconds, while history only changes at payment times.
/// </summary>
internal sealed class FundingHistoryCache(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<FundingHistoryCache> logger)
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(1);
    // A day more than the longest window, so the payment before the window is known.
    private static readonly TimeSpan Depth = TimeSpan.FromDays(HistoricalSpreadCalculator.MaxDays + 1);
    private static readonly IReadOnlyDictionary<(ExchangeId, Symbol), FundingPoint[]> Empty =
        new Dictionary<(ExchangeId, Symbol), FundingPoint[]>();

    private readonly SemaphoreSlim _reload = new(1, 1);
    private IReadOnlyDictionary<(ExchangeId, Symbol), FundingPoint[]> _payments = Empty;
    private DateTimeOffset _loadedAt = DateTimeOffset.MinValue;

    public async Task<IReadOnlyDictionary<(ExchangeId, Symbol), FundingPoint[]>> GetAsync(CancellationToken cancellationToken)
    {
        if (timeProvider.GetUtcNow() - _loadedAt < MaxAge)
            return _payments;

        await _reload.WaitAsync(cancellationToken);
        try
        {
            var now = timeProvider.GetUtcNow();
            if (now - _loadedAt < MaxAge)
                return _payments;

            using var scope = scopeFactory.CreateScope();
            var module = scope.ServiceProvider.GetService<IHistoricalRatesModule>();
            if (module is not null)
            {
                var payments = await module.GetPaymentsAsync(now - Depth, now, cancellationToken);
                _payments = payments
                    .GroupBy(payment => (payment.Exchange, payment.Symbol))
                    .ToDictionary(
                        group => group.Key,
                        group => group.Select(payment => new FundingPoint(payment.FundingTime, payment.FundingRate))
                            .OrderBy(point => point.Time)
                            .ToArray());
            }
            _loadedAt = now;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Keep serving the previous data; the table works without history.
            logger.LogWarning(exception, "Failed to load funding history for arbitrage statistics");
            _loadedAt = timeProvider.GetUtcNow();
        }
        finally
        {
            _reload.Release();
        }
        return _payments;
    }
}
