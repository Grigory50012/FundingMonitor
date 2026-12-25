using FundingMonitor.CurrentMarketData.CollectCurrentMarketData;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace FundingMonitor.CurrentMarketData.UnitTests.CollectCurrentMarketData;

public sealed class CurrentDataCollectionOptionsTests
{
    [Theory]
    [InlineData("UpdateIntervalSeconds")]
    [InlineData("DeactivateMissingAfterMinutes")]
    public void Zero_IsRejected(string option)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [$"CurrentDataCollectionOptions:{option}"] = "0" })
            .Build();
        var services = new ServiceCollection();
        services.AddCurrentMarketDataModule(configuration);
        using var provider = services.BuildServiceProvider();

        var error = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<CurrentDataCollectionOptions>>().Value);
        Assert.Contains(option, error.Message);
    }
}
