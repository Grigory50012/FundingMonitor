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
        using var pass = new Pass(stoppingToken);
        try
        {
            var remaining = await CollectInBulkAsync(pass, exchange, due);
            await Parallel.ForEachAsync(
                remaining,
                new ParallelOptions
                {
                    MaxDegreeOfParallelism = options.Value.DefaultConcurrencyPerExchange,
                    CancellationToken = pass.Stop.Token
                },
                async (contract, cancellationToken) => await CollectContractAsync(pass, contract, cancellationToken));
        }
        catch (OperationCanceledException) when (pass.Stop.IsCancellationRequested)
        {
            if (stoppingToken.IsCancellationRequested)
                return;
        }

        logger.LogInformation(
            "History pass for {Exchange}: {Due} due, {Collected} collected, {Unpublished} not yet published, {Failed} failed in {DurationMs} ms",
            exchange.Value, due.Count, pass.Collected, pass.Unpublished, pass.Failed,
            (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }

    /// <summary>
    /// Stores the awaited payments of all due contracts with one request where the exchange has it, so they are
    /// seen within seconds even when reading contracts one by one takes minutes (Binance allows 500 history
    /// requests per 5 minutes). Returns the contracts whose whole window still has to be read.
    /// </summary>
    private async Task<IReadOnlyList<CurrentMarketDataView>> CollectInBulkAsync(
        Pass pass,
        ExchangeId exchange,
        IReadOnlyList<CurrentMarketDataView> due)
    {
        var awaited = due.Select(HistoryCollectionSchedule.ExpectedPayment).OfType<DateTimeOffset>().ToArray();
        // One contract is read whole for the price of the same request.
        if (awaited.Length < 2)
            return due;

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var latest = await scope.ServiceProvider.GetRequiredService<BulkPaymentsCollector>().CollectAsync(
                exchange,
                due.Select(contract => contract.Symbol).ToHashSet(),
                awaited.Min() - HistoryCollectionSchedule.PaymentTimeTolerance,
                pass.Stop.Token);
            if (latest is null)
                return due;

            var remaining = new List<CurrentMarketDataView>();
            foreach (var contract in due)
            {
                DateTimeOffset? payment = latest.TryGetValue(contract.Symbol, out var time) ? time : null;
                switch (schedule.RecordBulk(contract, payment))
                {
                    case BulkOutcome.Collected: pass.Collected++; break;
                    case BulkOutcome.Unpublished: pass.Unpublished++; break;
                    default: remaining.Add(contract); break;
                }
            }
            logger.LogInformation(
                "History of {Exchange}: last payments of {Payments} contracts stored with one request, {Remaining} of {Due} need the whole window",
                exchange.Value, latest.Count, remaining.Count, due.Count);
            return remaining;
        }
        catch (Exception exception) when (!pass.Stop.IsCancellationRequested)
        {
            logger.LogWarning(exception,
                "Last payments of {Exchange} were not stored together; reading contracts one by one", exchange.Value);
            return due;
        }
    }

    private async Task CollectContractAsync(Pass pass, CurrentMarketDataView contract, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var latest = await scope.ServiceProvider.GetRequiredService<HistoricalRatesCollector>()
                .CollectAsync(contract.Exchange, contract.Symbol, cancellationToken);
            Interlocked.Increment(ref schedule.RecordSuccess(contract, latest) ? ref pass.Collected : ref pass.Unpublished);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (IsExchangeWide(exception, out var errorCode))
        {
            Interlocked.Increment(ref pass.Failed);
            var delay = schedule.RecordFailure(contract);
            if (Interlocked.Increment(ref pass.ExchangeWideErrors) == 1)
                LogContractFailure(exception, contract, delay);
            // Only the confirming error pauses the exchange; the rest arrive while the pass stops.
            else if (!pass.Stop.IsCancellationRequested)
                await PauseExchangeAsync(pass, contract.Exchange, errorCode);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            // A request cut short by the pause may surface as an exchange error.
        }
        catch (Exception exception)
        {
            Interlocked.Increment(ref pass.Failed);
            LogContractFailure(exception, contract, schedule.RecordFailure(contract));
        }
    }

    private async Task PauseExchangeAsync(Pass pass, ExchangeId exchange, string errorCode)
    {
        var until = schedule.PauseExchange(exchange);
        logger.LogWarning(
            "History collection for {Exchange} paused until {PausedUntil:HH:mm} UTC: {ErrorCode}",
            exchange.Value, until, errorCode);
        await pass.Stop.CancelAsync();
    }

    private static bool IsExchangeWide(Exception exception, out string errorCode)
    {
        errorCode = (exception as HistoricalRatesCollector.ExchangeRequestException)?.Error.Code ?? string.Empty;
        return ExchangeWideErrors.Contains(errorCode);
    }

    /// <summary>One failure is retried quietly; a contract whose delay has grown to the longest one needs attention.</summary>
    private void LogContractFailure(Exception exception, CurrentMarketDataView contract, TimeSpan delay)
    {
        if (delay >= HistoryCollectionSchedule.MaxRetryDelay)
            logger.LogWarning(exception,
                "History for {Exchange} {Symbol} has not been collected for over an hour",
                contract.Exchange.Value, contract.Symbol.Value);
        else
            logger.LogDebug(exception,
                "History for {Exchange} {Symbol} failed; retrying in {RetryMinutes} min",
                contract.Exchange.Value, contract.Symbol.Value, delay.TotalMinutes);
    }

    /// <summary>One run over the due contracts of an exchange; the counters are changed by parallel requests.</summary>
    private sealed class Pass(CancellationToken stoppingToken) : IDisposable
    {
        public int Collected;
        public int Unpublished;
        public int Failed;
        public int ExchangeWideErrors;

        /// <summary>Cancelled when the application stops or the exchange is paused.</summary>
        public CancellationTokenSource Stop { get; } = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);

        public void Dispose() => Stop.Dispose();
    }
}
