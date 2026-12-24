namespace FundingMonitor.ApiHost.IntegrationTests.Contracts;

internal static class ExpectedRoutes
{
    internal static readonly string[] Paths =
    [
        "/api/v1/History?symbol=BTC-USDT",
        "/api/v1/Arbitrage/funding",
        "/api/v1/Arbitrage/futures",
        "/api/v1/Arbitrage/coins",
        // Without quotes the pair is NotFound by design; an invalid request still shows the route is mapped.
        "/api/v1/Arbitrage/funding/pair?symbol=BTC",
        "/api/v1/Positions",
        // An invalid coin answers 400 without asking CoinMarketCap; it still shows the route is mapped.
        "/api/v1/Coins/BTC-USDT/icon",
        "/health",
        "/openapi/v1.json"
    ];
}