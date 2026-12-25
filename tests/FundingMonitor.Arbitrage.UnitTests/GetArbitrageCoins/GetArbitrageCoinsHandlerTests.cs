using FundingMonitor.Arbitrage.GetArbitrageCoins;
using FundingMonitor.Arbitrage.UnitTests.TestData;
using Xunit;

namespace FundingMonitor.Arbitrage.UnitTests.GetArbitrageCoins;

public sealed class GetArbitrageCoinsHandlerTests
{
    [Fact]
    public async Task HandleAsync_ListsPairedCoinsUnderCommonNames()
    {
        var current = new StubCurrentMarketDataModule(
        [
            Quotes.Create("Binance", "1000PEPE-USDT", 0.0062m, 0.0001m, 10.95m),
            Quotes.Create("OKX", "PEPE-USDT", 0.0000062m, -0.0001m, -10.95m),
            Quotes.Create("Bybit", "PUMPFUN-USDT", 0.0023m, 0.0001m, 10.95m),
            Quotes.Create("OKX", "PUMP-USDT", 0.0023m, -0.0001m, -10.95m),
            Quotes.Create("Binance", "BTC-USDT", 100m, 0.0001m, 10.95m),
            Quotes.Create("Bybit", "BTC-USDT", 100m, 0.0001m, 10.95m),
            // Listed on one exchange only: nothing to pair.
            Quotes.Create("Binance", "SOLO-USDT", 1m, 0.0001m, 10.95m),
            // One ticker, two assets: the price guard keeps them apart.
            Quotes.Create("Binance", "BB-USDT", 0.1m, 0.0001m, 10.95m),
            Quotes.Create("Bybit", "BB-USDT", 150m, -0.0001m, -10.95m)
        ]);
        var handler = new GetArbitrageCoinsHandler(ArbitrageServices.Quotes(current));

        var coins = await handler.HandleAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["BTC-USDT", "PEPE-USDT", "PUMP-USDT"], coins);
    }
}
