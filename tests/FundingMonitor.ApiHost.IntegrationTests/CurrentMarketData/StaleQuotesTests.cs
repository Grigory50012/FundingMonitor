using FundingMonitor.ApiHost.IntegrationTests.Infrastructure;
using FundingMonitor.CurrentMarketData;
using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace FundingMonitor.ApiHost.IntegrationTests.CurrentMarketData;

/// <summary>The cutoff from the host's configuration reaches the store.</summary>
public sealed class StaleQuotesTests(OfflineApiFactory host) : IClassFixture<OfflineApiFactory>
{
    [Fact]
    public async Task Quote_ExpiresAfterTheConfiguredCutoff()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 9, 8, 12, 0, 0, TimeSpan.Zero));
        await using var factory = host.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("CurrentDataCollectionOptions:DeactivateMissingAfterMinutes", "7");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
            });
        });
        var binance = ExchangeId.Parse("Binance");
        factory.Services.GetRequiredService<CurrentMarketDataStore>().Store(binance,
        [
            new CurrentRateSnapshot(binance, Symbol.Create("BTC-USDT"), 65_000m, 0.0001m, 8,
                clock.GetUtcNow().AddHours(4), clock.GetUtcNow())
        ]);

        clock.Advance(TimeSpan.FromMinutes(7));
        Assert.Single(await ReadAsync(factory.Services));
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Empty(await ReadAsync(factory.Services));
    }

    private static async Task<IReadOnlyList<CurrentMarketDataView>> ReadAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ICurrentMarketDataModule>()
            .GetCurrentMarketDataAsync(TestContext.Current.CancellationToken);
    }
}
