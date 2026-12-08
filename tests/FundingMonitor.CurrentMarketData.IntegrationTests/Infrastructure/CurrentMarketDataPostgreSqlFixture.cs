using FundingMonitor.CurrentMarketData.CollectCurrentMarketData;
using FundingMonitor.CurrentMarketData.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Testcontainers.PostgreSql;
using Xunit;

namespace FundingMonitor.CurrentMarketData.IntegrationTests.Infrastructure;

public sealed class CurrentMarketDataPostgreSqlFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("current_rates_tests")
        .WithUsername("postgres")
        .WithPassword("postgres")
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        await using var context = await CreateDbContextAsync();
        await context.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _container.DisposeAsync();
    }

    public async Task ResetAsync()
    {
        await using var context = await CreateDbContextAsync();
        await context.Database.ExecuteSqlRawAsync(
            "TRUNCATE TABLE current_rates.\"CurrentFundingRates\" RESTART IDENTITY CASCADE");
    }

    public Task<CurrentMarketDataDbContext> CreateDbContextAsync()
    {
        var options = new DbContextOptionsBuilder<CurrentMarketDataDbContext>()
            .UseNpgsql(ConnectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "current_rates"))
            .Options;
        return Task.FromResult(new CurrentMarketDataDbContext(options));
    }

    public ValueTask<AsyncServiceScope> CreateScopeAsync(
        SaveChangesInterceptor? interceptor = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(Options.Create(new CurrentDataCollectionOptions
        {
            DeactivateMissingAfterMinutes = 5
        }));
        services.AddDbContext<CurrentMarketDataDbContext>(options =>
        {
            options.UseNpgsql(ConnectionString);
            if (interceptor is not null)
                options.AddInterceptors(interceptor);
        });
        services.AddScoped<ICurrentMarketDataRepository, CurrentMarketDataRepository>();

        return ValueTask.FromResult(services.BuildServiceProvider().CreateAsyncScope());
    }
}
