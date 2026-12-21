using FundingMonitor.HistoricalRates.Persistence;
using FundingMonitor.Positions.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FundingMonitor.DatabaseMigrator;

public sealed class ModuleDatabaseMigrator(HistoricalRatesDbContext historicalRates, PositionsDbContext positions)
{
    /// <summary>
    /// Schemas of modules that no longer keep data. CurrentMarketData keeps its quotes in memory
    /// since 2026-12-09 (ADR 0015); dropping its schema here is idempotent, unlike a migration
    /// that would need the module to keep an empty DbContext.
    /// </summary>
    private const string DropRetiredSchemas = "DROP SCHEMA IF EXISTS current_rates CASCADE";

    public async Task MigrateAsync(CancellationToken cancellationToken = default)
    {
        await historicalRates.Database.MigrateAsync(cancellationToken);
        await positions.Database.MigrateAsync(cancellationToken);
        await historicalRates.Database.ExecuteSqlRawAsync(DropRetiredSchemas, cancellationToken);
    }
}
