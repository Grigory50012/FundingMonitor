using FundingMonitor.CurrentMarketData.CollectCurrentMarketData;
using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.CurrentMarketData.Persistence;
using FundingMonitor.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FundingMonitor.CurrentMarketData.GetCurrentMarketData;

internal sealed class CurrentMarketDataReader(
    CurrentMarketDataDbContext dbContext,
    TimeProvider timeProvider,
    IOptions<CurrentDataCollectionOptions> options) : ICurrentMarketDataModule
{
    public async Task<IReadOnlyList<CurrentMarketDataView>> GetCurrentMarketDataAsync(
        CurrentMarketDataQuery query,
        CancellationToken cancellationToken)
    {
        var cutoff = timeProvider.GetUtcNow().AddMinutes(-options.Value.DeactivateMissingAfterMinutes);
        var databaseQuery = dbContext.CurrentFundingRates
            .AsNoTracking()
            .Where(item => item.IsActive && item.LastSeenOnUtc >= cutoff);

        if (query.Exchanges is { Count: > 0 })
        {
            var exchanges = query.Exchanges.Select(item => item.Value).ToArray();
            databaseQuery = databaseQuery.Where(item => ((IEnumerable<string>)exchanges).Contains(item.Exchange));
        }

        if (!string.IsNullOrWhiteSpace(query.Symbol))
        {
            var baseAsset = query.Symbol.Trim().ToUpperInvariant();
            databaseQuery = databaseQuery.Where(item => item.BaseAsset == baseAsset);
        }

        var rows = await databaseQuery
            .OrderBy(item => item.NormalizedSymbol)
            .ThenBy(item => item.Exchange)
            .ToListAsync(cancellationToken);
        return rows.Select(ToView).ToArray();
    }

    internal static CurrentMarketDataView ToView(CurrentFundingRateDb row) => new(
        ExchangeId.Parse(row.Exchange),
        Symbol.Create(row.NormalizedSymbol),
        row.MarkPrice,
        row.IndexPrice,
        row.FundingRate,
        row.FundingIntervalHours,
        row.NextFundingTime,
        row.LastSeenOnUtc,
        row.IsActive,
        // A rate without a known interval cannot be annualized; 0 keeps the contract non-nullable.
        row.FundingRate is { } rate && row.FundingIntervalHours is > 0 and int hours
            ? FundingApr.Calculate(rate, hours)
            : 0m,
        row.BidPrice,
        row.AskPrice,
        row.Volume24hUsd,
        row.OpenInterestUsd,
        row.FundingRateCap,
        row.FundingRateFloor);
}
