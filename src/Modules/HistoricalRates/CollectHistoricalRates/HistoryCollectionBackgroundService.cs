using System.Diagnostics;
using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.HistoricalRates.Persistence;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FundingMonitor.HistoricalRates.CollectHistoricalRates;

/// <summary>
/// Every few seconds reads the active contracts and collects the history of those whose latest
/// payment is missing. Each exchange runs its own pass, so a slow or blocked exchange never
/// holds back the others; a pass still running is not started again.
/// </summary>
internal sealed class HistoryCollectionBackgroundService(
    IServiceScopeFactory scopeFactory,
    HistoryCollectionSchedule schedule,
    IOptions<HistoricalDataCollectionOptions> options,
    TimeProvider timeProvider,
    ILogger<HistoryCollectionBackgroundService> logger) : BackgroundService
{
    /// <summary>
    /// How often the due contracts are checked. The check only reads quotes in memory, and a payment
    /// is due as soon as the quotes show the next one, so a short interval starts a pass within seconds
    /// of the payment: the dashboard re-reads history at HH:01, a minute after the usual payment time.
    /// </summary>
    internal static readonly TimeSpan PassInterval = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Errors that usually concern the whole exchange rather than one contract. The exchange is paused
    /// only when a second contract of the same pass confirms it, so one contract that keeps failing
    /// this way is delayed on its own and does not stop the others.
    /// </summary>
    private static readonly HashSet<string> ExchangeWideErrors =
        ["Exchange.RateLimited", "Exchange.GeoRestricted", "Exchange.AccessDenied", "Exchange.Authentication"];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var passes = new Dictionary<ExchangeId, Task>();
        var seeded = false;
        using var timer = new PeriodicTimer(PassInterval, timeProvider);
        try
        {
            do
            {
                try
                {
                    if (!seeded)
                    {
                        await SeedAsync(stoppingToken);
                        seeded = true;
                    }
                    StartPasses(passes, await ReadContractsAsync(stoppingToken), stoppingToken);
                }
                catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogWarning(exception, "History collection pass skipped; retrying at the next check");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }

        await Task.WhenAll(passes.Values);
    }

    private async Task SeedAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var latest = await scope.ServiceProvider.GetRequiredService<IHistoricalRatesRepository>()
            .GetLatestPaymentsAsync(cancellationToken);
        schedule.Seed(latest);
        logger.LogInformation("History collection started with {Contracts} contracts in the stored history", latest.Count);
    }

    private async Task<IReadOnlyList<CurrentMarketDataView>> ReadContractsAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ICurrentMarketDataModule>()
            .GetCurrentMarketDataAsync(cancellationToken);
    }

    private void StartPasses(
        Dictionary<ExchangeId, Task> passes,
        IReadOnlyList<CurrentMarketDataView> contracts,
        CancellationToken stoppingToken)
    {
        foreach (var exchange in contracts.Select(contract => contract.Exchange).Distinct())
        {
            if (passes.TryGetValue(exchange, out var running) && !running.IsCompleted)
                continue;
            var due = schedule.SelectDue(exchange, contracts);
            if (due.Count > 0)
                passes[exchange] = RunPassAsync(exchange, due, stoppingToken);
        }
    }

    private async Task RunPassAsync(
        ExchangeId exchange,
        IReadOnlyList<CurrentMarketDataView> due,
        CancellationToken stoppingToken)
    {
        var started = Stopwatch.GetTimestamp();
        int collected = 0, unpublished = 0, failed = 0, exchangeWideErrors = 0;
        using var exchangePause = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        try
        {
            await Parallel.ForEachAsync(
                due,
                new ParallelOptions
                {
                    MaxDegreeOfParallelism = options.Value.DefaultConcurrencyPerExchange,
                    CancellationToken = exchangePause.Token
                },
                async (contract, cancellationToken) =>
                {
                    try
                    {
                        await using var scope = scopeFactory.CreateAsyncScope();
                        var latest = await scope.ServiceProvider.GetRequiredService<HistoricalRatesCollector>()
                            .CollectAsync(contract.Exchange, contract.Symbol, cancellationToken);
                        Interlocked.Increment(ref schedule.RecordSuccess(contract, latest) ? ref collected : ref unpublished);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (HistoricalRatesCollector.ExchangeRequestException exception)
                        when (ExchangeWideErrors.Contains(exception.Error.Code))
                    {
                        Interlocked.Increment(ref failed);
                        var delay = schedule.RecordFailure(contract);
                        if (Interlocked.Increment(ref exchangeWideErrors) == 1)
                        {
                            logger.LogDebug(
                                "History for {Exchange} {Symbol} failed with {ErrorCode}; retrying in {RetryMinutes} min unless another contract confirms it",
                                exchange.Value, contract.Symbol.Value, exception.Error.Code, delay.TotalMinutes);
                            return;
                        }
                        // Only the confirming error pauses the exchange; the rest arrive while the pass stops.
                        if (exchangePause.IsCancellationRequested)
                            return;
                        var until = schedule.PauseExchange(exchange);
                        logger.LogWarning(
                            "History collection for {Exchange} paused until {PausedUntil:HH:mm} UTC: {ErrorCode}",
                            exchange.Value, until, exception.Error.Code);
                        await exchangePause.CancelAsync();
                    }
                    catch (Exception) when (cancellationToken.IsCancellationRequested)
                    {
                        // A request cut short by the pause may surface as an exchange error.
                    }
                    catch (Exception exception)
                    {
                        Interlocked.Increment(ref failed);
                        var delay = schedule.RecordFailure(contract);
                        if (delay >= HistoryCollectionSchedule.MaxRetryDelay)
                            logger.LogWarning(exception,
                                "History for {Exchange} {Symbol} has not been collected for over an hour",
                                exchange.Value, contract.Symbol.Value);
                        else
                            logger.LogDebug(exception,
                                "History for {Exchange} {Symbol} failed; retrying in {RetryMinutes} min",
                                exchange.Value, contract.Symbol.Value, delay.TotalMinutes);
                    }
                });
        }
        catch (OperationCanceledException) when (exchangePause.IsCancellationRequested)
        {
            if (stoppingToken.IsCancellationRequested)
                return;
        }

        logger.LogInformation(
            "History pass for {Exchange}: {Due} due, {Collected} collected, {Unpublished} not yet published, {Failed} failed in {DurationMs} ms",
            exchange.Value, due.Count, collected, unpublished, failed,
            (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }
}
