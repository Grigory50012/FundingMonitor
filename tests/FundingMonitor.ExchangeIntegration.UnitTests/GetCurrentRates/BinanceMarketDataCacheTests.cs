using FundingMonitor.ExchangeIntegration.Gateways;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace FundingMonitor.ExchangeIntegration.UnitTests.GetCurrentRates;

public sealed class BinanceMarketDataCacheTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly BinanceMarketDataCache _cache;

    public BinanceMarketDataCacheTests() =>
        _cache = new BinanceMarketDataCache(_time, NullLogger<BinanceMarketDataCache>.Instance);

    [Fact]
    public async Task OpenInterestBatch_TakesNeverReadSymbolsThenTheOldest()
    {
        await RefreshAsync("AUSDT");
        _time.Advance(TimeSpan.FromSeconds(5));
        await RefreshAsync("BUSDT");

        Assert.Equal(["CUSDT", "AUSDT", "BUSDT"], _cache.SelectBatch(["BUSDT", "AUSDT", "CUSDT"]));
    }

    [Fact]
    public void OpenInterestBatch_IsLimitedAndSkipsDuplicates()
    {
        var symbols = Enumerable.Range(0, BinanceMarketDataCache.BatchSize + 5).Select(index => $"S{index:D3}USDT").ToArray();

        Assert.Equal(symbols.Take(BinanceMarketDataCache.BatchSize), _cache.SelectBatch(symbols.Concat(symbols)));
    }

    [Fact]
    public async Task OpenInterestFailure_KeepsTheValueAndMovesTheSymbolToTheEnd()
    {
        await RefreshAsync("AUSDT");
        _time.Advance(TimeSpan.FromSeconds(3));
        await RefreshAsync("BUSDT");
        _time.Advance(TimeSpan.FromSeconds(3));

        for (var attempt = 0; attempt < 250 && _cache.SelectBatch(["AUSDT", "BUSDT"])[0] == "AUSDT"; attempt++)
        {
            _cache.StartRefresh(["AUSDT"], (_, _) => throw new HttpRequestException("down"));
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        Assert.Equal(["BUSDT", "AUSDT"], _cache.SelectBatch(["AUSDT", "BUSDT"]));
        Assert.Equal(1m, _cache.Get("AUSDT"));
    }

    private async Task RefreshAsync(string symbol)
    {
        // A refresh is skipped while the previous one is finishing, so it is started until the value appears.
        for (var attempt = 0; attempt < 250 && _cache.Get(symbol) is null; attempt++)
        {
            _cache.StartRefresh([symbol], (_, _) => Task.FromResult(1m));
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        Assert.Equal(1m, _cache.Get(symbol));
    }
}
