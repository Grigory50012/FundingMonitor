using FundingMonitor.CurrentMarketData.Persistence;
using FundingMonitor.HistoricalRates.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FundingMonitor.DatabaseMigrator;

public sealed class ModuleDatabaseMigrator(
    CurrentMarketDataDbContext currentMarketData,
    HistoricalRatesDbContext historicalRates)
{
    public async Task MigrateAsync(CancellationToken cancellationToken = default)
    {
        await currentMarketData.Database.MigrateAsync(cancellationToken);
        await historicalRates.Database.MigrateAsync(cancellationToken);
    }
}
