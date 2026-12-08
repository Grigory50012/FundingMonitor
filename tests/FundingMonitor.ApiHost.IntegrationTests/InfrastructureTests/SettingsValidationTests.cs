using FundingMonitor.CurrentMarketData;
using FundingMonitor.CurrentMarketData.CollectCurrentMarketData;
using FundingMonitor.HistoricalRates;
using FundingMonitor.HistoricalRates.CollectHistoricalRates;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace FundingMonitor.ApiHost.IntegrationTests.InfrastructureTests;

public sealed class SettingsValidationTests
{
    [Theory]
    [InlineData("CurrentDataCollectionOptions:UpdateIntervalSeconds")]
    [InlineData("CurrentDataCollectionOptions:DeactivateMissingAfterMinutes")]
    [InlineData("HistoricalDataCollectionOptions:DefaultConcurrencyPerExchange")]
    public void ZeroIsRejected(string key)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [key] = "0" })
            .Build();
        var services = new ServiceCollection();
        services.AddCurrentMarketDataModule(configuration);
        services.AddHistoricalRatesModule(configuration);
        using var provider = services.BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() =>
        {
            _ = provider.GetRequiredService<IOptions<CurrentDataCollectionOptions>>().Value;
            _ = provider.GetRequiredService<IOptions<HistoricalDataCollectionOptions>>().Value;
        });
    }

    [Fact]
    public void DefaultsAreValid()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();
        services.AddCurrentMarketDataModule(configuration);
        services.AddHistoricalRatesModule(configuration);
        using var provider = services.BuildServiceProvider();

        Assert.Equal(5, provider.GetRequiredService<IOptions<CurrentDataCollectionOptions>>().Value.UpdateIntervalSeconds);
        Assert.Equal(10, provider.GetRequiredService<IOptions<HistoricalDataCollectionOptions>>().Value.DefaultConcurrencyPerExchange);
    }
}
