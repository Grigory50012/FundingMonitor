using FundingMonitor.CurrentMarketData.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FundingMonitor.CurrentMarketData.PublishPendingEvents;

/// <summary>
/// Deletes published Outbox messages older than <see cref="OutboxOptions.RetentionDays"/>,
/// at start and then once a day. Unpublished messages are kept whatever their age.
/// </summary>
internal sealed class OutboxCleanupService(
    IDbContextFactory<CurrentMarketDataDbContext> contextFactory,
    IOptions<OutboxOptions> options,
    TimeProvider timeProvider,
    ILogger<OutboxCleanupService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, timeProvider);
        do
        {
            try
            {
                var deleted = await DeleteProcessedAsync(stoppingToken);
                logger.LogInformation("Outbox cleanup deleted {DeletedCount} published messages", deleted);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Outbox cleanup failed");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal async Task<int> DeleteProcessedAsync(CancellationToken cancellationToken)
    {
        var cutoff = timeProvider.GetUtcNow().AddDays(-options.Value.RetentionDays);
        await using var dbContext = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.OutboxMessages
            .Where(message => message.ProcessedOnUtc != null && message.ProcessedOnUtc < cutoff)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
