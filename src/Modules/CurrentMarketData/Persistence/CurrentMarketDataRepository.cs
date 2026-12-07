using FundingMonitor.CurrentMarketData.CollectCurrentMarketData;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FundingMonitor.CurrentMarketData.Persistence;

internal sealed class CurrentMarketDataRepository(
    CurrentMarketDataDbContext dbContext,
    TimeProvider timeProvider,
    IOptions<CurrentDataCollectionOptions> options)
    : ICurrentMarketDataRepository
{
    public async Task<int> StoreSnapshotAsync(
        ExchangeId exchange,
        IReadOnlyCollection<CurrentRateSnapshot> snapshots,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var exchangeName = exchange.Value;
        var existing = await dbContext.CurrentFundingRates
            .Where(item => item.Exchange == exchangeName)
            .ToListAsync(cancellationToken);
        var existingBySymbol = existing.ToDictionary(
            item => item.NormalizedSymbol,
            StringComparer.OrdinalIgnoreCase);
        var currentSymbols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var now = timeProvider.GetUtcNow();
        var eventCount = 0;

        foreach (var rate in snapshots.Where(item => item.Exchange == exchange))
        {
            currentSymbols.Add(rate.Symbol.Value);
            existingBySymbol.TryGetValue(rate.Symbol.Value, out var entity);
            if (entity is null || entity.NextFundingTime != rate.NextFundingTime)
            {
                dbContext.OutboxMessages.Add(new OutboxMessage
                {
                    Id = Guid.NewGuid(),
                    Exchange = exchangeName,
                    Symbol = rate.Symbol.Value,
                    NextFundingTime = rate.NextFundingTime,
                    OccurredOnUtc = now
                });
                eventCount++;
            }

            if (entity is null)
            {
                dbContext.CurrentFundingRates.Add(CreateEntity(rate));
                continue;
            }

            Apply(rate, entity);
        }

        var cutoff = now.AddMinutes(
            -options.Value.DeactivateMissingAfterMinutes);
        foreach (var missing in existing.Where(item =>
                     item.IsActive &&
                     !currentSymbols.Contains(item.NormalizedSymbol) &&
                     item.LastSeenOnUtc < cutoff))
            missing.IsActive = false;

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return eventCount;
    }

    private static CurrentFundingRateDb CreateEntity(CurrentRateSnapshot snapshot)
    {
        var separator = snapshot.Symbol.Value.IndexOf('-');
        var entity = new CurrentFundingRateDb
        {
            Exchange = snapshot.Exchange.Value,
            NormalizedSymbol = snapshot.Symbol.Value,
            BaseAsset = snapshot.Symbol.Value[..separator],
            QuoteAsset = snapshot.Symbol.Value[(separator + 1)..]
        };
        Apply(snapshot, entity);
        return entity;
    }

    private static void Apply(CurrentRateSnapshot snapshot, CurrentFundingRateDb entity)
    {
        entity.MarkPrice = snapshot.MarkPrice;
        entity.IndexPrice = snapshot.IndexPrice;
        entity.BidPrice = snapshot.BidPrice;
        entity.AskPrice = snapshot.AskPrice;
        entity.Volume24hUsd = snapshot.Volume24hUsd;
        entity.OpenInterestUsd = snapshot.OpenInterestUsd;
        entity.FundingRateCap = snapshot.FundingRateCap;
        entity.FundingRateFloor = snapshot.FundingRateFloor;
        entity.FundingRate = snapshot.FundingRate;
        entity.FundingIntervalHours = snapshot.FundingIntervalHours;
        entity.NextFundingTime = snapshot.NextFundingTime;
        entity.LastSeenOnUtc = snapshot.ObservedOnUtc;
        entity.IsActive = true;
    }
}
