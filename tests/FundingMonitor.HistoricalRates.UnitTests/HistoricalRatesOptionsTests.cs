using FundingMonitor.HistoricalRates.CleanupHistoricalRates;
using FundingMonitor.HistoricalRates.CollectHistoricalRates;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace FundingMonitor.HistoricalRates.UnitTests;

public sealed class HistoricalRatesOptionsTests
{
    [Fact]
    public void ZeroConcurrency_IsRejected() =>
        AssertRejected<HistoricalDataCollectionOptions>("HistoricalDataCollectionOptions:DefaultConcurrencyPerExchange");

    [Fact]
    public void ZeroRetention_IsRejected() =>
        // The cleanup would delete the whole history.
        AssertRejected<HistoricalRatesCleanupOptions>("HistoricalRatesCleanup:RetentionDays");

    private static void AssertRejected<TOptions>(string key) where TOptions : class
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [key] = "0" })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddHistoricalRatesModule(configuration);
        using var provider = services.BuildServiceProvider();

        var error = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<TOptions>>().Value);
        Assert.Contains(key.Split(':')[1], error.Message);
    }
}
