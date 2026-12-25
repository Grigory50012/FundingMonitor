using FundingMonitor.CurrentMarketData.GetOrderBook;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace FundingMonitor.CurrentMarketData.UnitTests.GetOrderBook;

public sealed class OrderBookCacheTests
{
    private static readonly ExchangeId Bybit = ExchangeId.Parse("Bybit");
    private static readonly Symbol Fight = Symbol.Create("FIGHT-USDT");

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 13, 12, 0, 0, TimeSpan.Zero));
    private readonly CountingModule _module = new();
    private readonly OrderBookCache _cache;

    public OrderBookCacheTests()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IExchangeOrderBookModule>(_module);
        _cache = new OrderBookCache(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), _clock);
    }

    [Fact]
    public async Task RequestsWithinASecond_ShareOneExchangeRequest()
    {
        var token = TestContext.Current.CancellationToken;
        await Task.WhenAll(_cache.GetAsync(Bybit, Fight, token), _cache.GetAsync(Bybit, Fight, token));
        _clock.Advance(TimeSpan.FromMilliseconds(900));
        await _cache.GetAsync(Bybit, Fight, token);

        Assert.Equal(1, _module.Calls);
    }

    [Fact]
    public async Task AfterASecond_TheBookIsReadAgain_AndOtherPairsAreSeparate()
    {
        var token = TestContext.Current.CancellationToken;
        await _cache.GetAsync(Bybit, Fight, token);
        _clock.Advance(OrderBookCache.Lifetime);
        await _cache.GetAsync(Bybit, Fight, token);
        await _cache.GetAsync(ExchangeId.Parse("Binance"), Fight, token);

        Assert.Equal(3, _module.Calls);
    }

    [Fact]
    public async Task SlowExchange_IsAnExchangeTimeout_NotACancellation()
    {
        var token = TestContext.Current.CancellationToken;
        _module.Hangs = true;
        var request = _cache.GetAsync(Bybit, Fight, token);
        await _module.Started.Task.WaitAsync(TimeSpan.FromSeconds(5), token);

        _clock.Advance(OrderBookCache.RequestTimeout);
        var result = await request.WaitAsync(TimeSpan.FromSeconds(5), token);

        Assert.False(result.IsSuccess);
        Assert.Equal("Exchange.Timeout", result.Error!.Code);
    }

    private sealed class CountingModule : IExchangeOrderBookModule
    {
        private int _calls;
        public int Calls => _calls;
        public bool Hangs { get; set; }
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<Result<OrderBookSnapshot>> GetOrderBookAsync(
            ExchangeId exchange, Symbol symbol, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            await Task.Yield();
            Started.TrySetResult();
            if (Hangs)
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return Result<OrderBookSnapshot>.Success(new OrderBookSnapshot(exchange, symbol, [], [], DateTimeOffset.UnixEpoch));
        }
    }
}
