using FundingMonitor.CurrentMarketData.CheckHealth;
using FundingMonitor.CurrentMarketData.CollectCurrentMarketData;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace FundingMonitor.CurrentMarketData.UnitTests.CheckHealth;

public sealed class CurrentQuotesHealthCheckTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly CurrentMarketDataStore _store;
    private readonly CurrentQuotesHealthCheck _check;

    public CurrentQuotesHealthCheckTests()
    {
        var options = Options.Create(new CurrentDataCollectionOptions { DeactivateMissingAfterMinutes = 5 });
        _store = new CurrentMarketDataStore(_clock, options);
        _check = new CurrentQuotesHealthCheck(_store, options);
    }

    [Fact]
    public async Task BeforeTheFirstQuotes_IsDegraded()
    {
        var result = await CheckAsync();

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Contains("first quotes", result.Description);
    }

    [Fact]
    public async Task EveryExchangeFresh_IsHealthy()
    {
        foreach (var exchange in ExchangeId.Supported)
            _store.Store(exchange, [Quote(exchange)]);

        Assert.Equal(HealthStatus.Healthy, (await CheckAsync()).Status);
    }

    [Fact]
    public async Task OneExchangeStale_IsDegradedAndNamesIt()
    {
        var stale = ExchangeId.Supported[0];
        _store.Store(stale, [Quote(stale)]);
        _clock.Advance(TimeSpan.FromMinutes(5).Add(TimeSpan.FromSeconds(1)));
        foreach (var exchange in ExchangeId.Supported.Skip(1))
            _store.Store(exchange, [Quote(exchange)]);

        var result = await CheckAsync();

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Contains(stale.Value, result.Description);
    }

    [Fact]
    public async Task EveryExchangeStale_IsUnhealthy()
    {
        foreach (var exchange in ExchangeId.Supported)
            _store.Store(exchange, [Quote(exchange)]);
        _clock.Advance(TimeSpan.FromMinutes(5).Add(TimeSpan.FromSeconds(1)));

        Assert.Equal(HealthStatus.Unhealthy, (await CheckAsync()).Status);
    }

    private Task<HealthCheckResult> CheckAsync() =>
        _check.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

    private CurrentRateSnapshot Quote(ExchangeId exchange) => new(
        exchange,
        Symbol.Create("BTC-USDT"),
        MarkPrice: 100m,
        FundingRate: 0.0001m,
        FundingIntervalHours: 8,
        NextFundingTime: Now.AddHours(4),
        ObservedOnUtc: _clock.GetUtcNow(),
        BidPrice: 99m,
        AskPrice: 101m);
}
