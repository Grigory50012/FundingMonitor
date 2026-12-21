using FundingMonitor.CurrentMarketData;
using FundingMonitor.ExchangeIntegration.Contracts;
using Microsoft.Extensions.DependencyInjection;
using FundingMonitor.DatabaseMigrator;
using FundingMonitor.HistoricalRates.Persistence;
using FundingMonitor.Positions.Persistence;
using Testcontainers.PostgreSql;
using Xunit;

namespace FundingMonitor.ApiHost.IntegrationTests.Infrastructure;

public sealed class PostgreSqlFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("funding_monitor_tests")
        .WithUsername("postgres")
        .WithPassword("postgres")
        .Build();

    private DatabaseResetter _resetter = null!;

    public FundingMonitorApiFactory Factory { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        Factory = new FundingMonitorApiFactory(_container.GetConnectionString());

        await using (var scope = Factory.Services.CreateAsyncScope())
        {
            await new ModuleDatabaseMigrator(
                scope.ServiceProvider.GetRequiredService<HistoricalRatesDbContext>(),
                scope.ServiceProvider.GetRequiredService<PositionsDbContext>())
                .MigrateAsync(TestContext.Current.CancellationToken);
        }

        _resetter = await DatabaseResetter.CreateAsync(_container.GetConnectionString());
    }

    public async ValueTask DisposeAsync()
    {
        if (Factory is not null)
            await Factory.DisposeAsync();

        await _container.DisposeAsync();
    }

    public Task ResetAsync()
    {
        Factory.Services.GetRequiredService<CurrentMarketDataStore>().Clear();
        return _resetter.ResetAsync();
    }

    internal Task SeedAsync(params CurrentRateSnapshot[] rates)
    {
        Seed(Factory.Services, rates);
        return Task.CompletedTask;
    }

    internal static void Seed(IServiceProvider services, params CurrentRateSnapshot[] rates)
    {
        var store = services.GetRequiredService<CurrentMarketDataStore>();
        foreach (var exchange in rates.GroupBy(rate => rate.Exchange))
            store.Store(exchange.Key, exchange.ToArray());
    }
}
