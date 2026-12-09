using FundingMonitor.CurrentMarketData.CollectCurrentMarketData;
using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace FundingMonitor.ApiHost.IntegrationTests.CurrentMarketData;

[Collection(PostgreSqlCollection.Name)]
/// <summary>The configured cutoff reaches the store through the host's DI and configuration.</summary>
public sealed class StaleQuotesTests(PostgreSqlFixture database) : IntegrationTestBase(database)
{
    [Fact]
    public async Task FailedCollection_AfterConfiguredCutoff_QuoteExpires()
    {
        var clock = new AdvancingClock();
        await using var factory = Fixture.Factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
            services.RemoveAll<IExchangeMarketDataModule>();
            services.AddSingleton<IExchangeMarketDataModule, UnavailableExchanges>();
            services.Configure<CurrentDataCollectionOptions>(options => options.DeactivateMissingAfterMinutes = 7);
        }));
        var ct = TestContext.Current.CancellationToken;
        PostgreSqlFixture.Seed(factory.Services, new FundingRateBuilder().LastSeenAt(clock.Now).Build());

        Assert.Single(await ReadAsync(factory.Services, ct));
        clock.Now = clock.Now.AddMinutes(7);
        Assert.Single(await ReadAsync(factory.Services, ct));
        clock.Now = clock.Now.AddSeconds(1);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<CurrentFundingRateCollector>()
                .CollectAsync(ExchangeId.Parse("Binance"), ct);
        }

        Assert.Empty(await ReadAsync(factory.Services, ct));
    }

    private static async Task<IReadOnlyList<CurrentMarketDataView>> ReadAsync(IServiceProvider services, CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ICurrentMarketDataModule>().GetCurrentMarketDataAsync(ct);
    }

    private sealed class AdvancingClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 9, 8, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class UnavailableExchanges : IExchangeMarketDataModule
    {
        public Task<Result<IReadOnlyList<CurrentRateSnapshot>>> GetCurrentRatesAsync(ExchangeId exchange, CancellationToken cancellationToken) =>
            Task.FromResult(Result<IReadOnlyList<CurrentRateSnapshot>>.Failure(new Error("Exchange.Timeout", "Controlled outage")));
        public Task<Result<IReadOnlyList<HistoricalRatePoint>>> GetHistoricalRatesAsync(HistoricalRatesRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
