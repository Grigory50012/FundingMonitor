using FundingMonitor.ApiHost.IntegrationTests.Infrastructure;
using FundingMonitor.DatabaseMigrator;
using FundingMonitor.HistoricalRates.Persistence;
using FundingMonitor.HistoricalRates;
using FundingMonitor.Positions;
using FundingMonitor.Positions.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace FundingMonitor.ApiHost.IntegrationTests.Migrations;

public sealed class ModuleDatabaseMigratorTests
{
    [Fact]
    public async Task MigrateAsync_CreatesOnlyOwnedSchemasAndDropsRetiredOnes()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var container = new PostgreSqlBuilder("postgres:17-alpine").Build();
        await container.StartAsync(cancellationToken);
        await using (var apiFactory = new FundingMonitorApiFactory(container.GetConnectionString()))
        {
            _ = apiFactory.Services;
            await using var emptyConnection = new NpgsqlConnection(container.GetConnectionString());
            await emptyConnection.OpenAsync(cancellationToken);
            await using var emptyTables = new NpgsqlCommand("""
                SELECT COUNT(*) FROM information_schema.tables
                WHERE table_schema NOT IN ('pg_catalog', 'information_schema');
                """, emptyConnection);
            Assert.Equal(0L, await emptyTables.ExecuteScalarAsync(cancellationToken));
        }
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = container.GetConnectionString()
            }).Build();
        var services = new ServiceCollection();
        services.AddHistoricalRatesPersistence(configuration);
        services.AddPositionsPersistence(configuration);
        services.AddScoped<ModuleDatabaseMigrator>();
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });
        Assert.Empty(provider.GetServices<IHostedService>());
        await using var scope = provider.CreateAsyncScope();
        var migrator = scope.ServiceProvider.GetRequiredService<ModuleDatabaseMigrator>();
        // A database from before 2026-12-09 still has the CurrentMarketData schema with quotes.
        await using (var legacy = new NpgsqlConnection(container.GetConnectionString()))
        {
            await legacy.OpenAsync(cancellationToken);
            await using var create = new NpgsqlCommand("""
                CREATE SCHEMA current_rates;
                CREATE TABLE current_rates."CurrentFundingRates" ("Id" int PRIMARY KEY);
                INSERT INTO current_rates."CurrentFundingRates" VALUES (1);
                """, legacy);
            await create.ExecuteNonQueryAsync(cancellationToken);
        }
        await migrator.MigrateAsync(cancellationToken);
        // A second migration run must preserve independently recorded migrations and owned schema.
        await migrator.MigrateAsync(cancellationToken);
        var historicalRates = scope.ServiceProvider.GetRequiredService<HistoricalRatesDbContext>();
        Assert.False(historicalRates.Database.HasPendingModelChanges());
        Assert.False(scope.ServiceProvider.GetRequiredService<PositionsDbContext>().Database.HasPendingModelChanges());

        await using var connection = new NpgsqlConnection(container.GetConnectionString());
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT table_schema, table_name
            FROM information_schema.tables
            WHERE table_schema NOT IN ('pg_catalog', 'information_schema');
            """, connection);
        var tables = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
                tables.Add($"{reader.GetString(0)}.{reader.GetString(1)}");
        }

        Assert.Equal(new[]
        {
            "historical_rates.HistoricalFundingRates",
            "historical_rates.__EFMigrationsHistory",
            "positions.Positions",
            "positions.__EFMigrationsHistory"
        }.Order(StringComparer.Ordinal), tables.Order(StringComparer.Ordinal));

        await using var schemas = new NpgsqlCommand("""
            SELECT schema_name FROM information_schema.schemata
            WHERE schema_name IN ('arbitrage', 'exchange_integration', 'current_rates');
            """, connection);
        await using var schemaReader = await schemas.ExecuteReaderAsync(cancellationToken);
        Assert.False(await schemaReader.ReadAsync(cancellationToken));
    }
}
