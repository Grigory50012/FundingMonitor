using Microsoft.Extensions.Logging;
using System.Net;
using Bybit.Net;
using Bybit.Net.Clients;
using Bybit.Net.Objects.Options;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.ExchangeIntegration.Gateways;
using FundingMonitor.ExchangeIntegration.IntegrationTests.Infrastructure;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace FundingMonitor.ExchangeIntegration.IntegrationTests.Gateways;

public sealed class BybitExchangeGatewayTests
{
    [Fact]
    public async Task GetCurrentRatesAsync_ValidPayload_MapsExchangeSymbolRateAndPrices()
    {
        await using var server = CreateServer();
        server.Respond("/v5/market/tickers", $$"""
            {"retCode":0,"retMsg":"OK","result":{"category":"linear","list":[{"symbol":"BTCUSDT","lastPrice":"100","indexPrice":"99","markPrice":"100","prevPrice24h":"99","price24hPcnt":"0.01","highPrice24h":"101","lowPrice24h":"98","prevPrice1h":"99","openInterest":"2","openInterestValue":"200","singleOpenInterest":"1","singleOpenInterestValue":"100","turnover24h":"1000","volume24h":"10","fundingRate":"0.001","nextFundingTime":"{{GatewayAssertions.NextFundingTime.ToUnixTimeMilliseconds()}}","fundingIntervalHour":"8","fundingCap":"0.02","ask1Size":"1","bid1Price":"99","ask1Price":"100","bid1Size":"1"}]},"retExtInfo":{},"time":{{GatewayAssertions.ObservedOnUtc.ToUnixTimeMilliseconds()}}}
            """);

        var rate = await GatewayAssertions.CurrentMapsAsync(CreateGateway(server), server, "/v5/market/tickers");
        Assert.Equal(1, server.CountRequests("/v5/market/tickers"));
        Assert.Equal(1000m, rate.Volume24hUsd);
        Assert.Equal(100m, rate.OpenInterestUsd);
        Assert.Equal(0.02m, rate.FundingRateCap);
        Assert.Equal(-0.02m, rate.FundingRateFloor);
        Assert.Null(rate.DelistingOnUtc);
    }

    [Fact]
    public async Task GetCurrentRatesAsync_Instruments_DropsStoppedSymbolsAndReadsDelistingFromEveryPage()
    {
        await using var server = CreateServer();
        var delisting = new DateTimeOffset(2026, 9, 9, 9, 0, 0, TimeSpan.Zero);
        var next = GatewayAssertions.NextFundingTime.ToUnixTimeMilliseconds();
        server.Respond("/v5/market/tickers", $$"""
            {"retCode":0,"retMsg":"OK","result":{"category":"linear","list":[
              {"symbol":"BTCUSDT","markPrice":"100","fundingRate":"0.001","nextFundingTime":"{{next}}","fundingIntervalHour":"8","bid1Price":"99","ask1Price":"100"},
              {"symbol":"ETHUSDT","markPrice":"10","fundingRate":"0.001","nextFundingTime":"{{next}}","fundingIntervalHour":"8","bid1Price":"9","ask1Price":"10"},
              {"symbol":"SOLUSDT","markPrice":"5","fundingRate":"0.001","nextFundingTime":"{{next}}","fundingIntervalHour":"8","bid1Price":"4","ask1Price":"5"}]},"time":0}
            """);
        server.RespondInOrder("/v5/market/instruments-info",
            Instruments("page2", ("BTCUSDT", "Trading", delisting.ToUnixTimeMilliseconds()), ("ETHUSDT", "Closed", 0)),
            Instruments("", ("SOLUSDT", "Trading", 0)));

        var result = await CreateGateway(server).GetCurrentRatesAsync(TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess, result.Error?.Code);
        var rates = result.Value!.Rates.ToDictionary(rate => rate.Symbol.Value);
        Assert.Equal(["BTC-USDT", "SOL-USDT"], rates.Keys.Order());
        Assert.Equal(delisting, rates["BTC-USDT"].DelistingOnUtc);
        Assert.Null(rates["SOL-USDT"].DelistingOnUtc);
        Assert.Equal(["BTC-USDT", "SOL-USDT"], result.Value!.TradingSymbols!.Select(symbol => symbol.Value).Order());
        // Two pages of the default list, then the pre-market list (answered with the last page again).
        Assert.Equal(3, server.CountRequests("/v5/market/instruments-info"));
        Assert.Contains(server.Requests, request => request.Contains("cursor=page2", StringComparison.Ordinal));
        Assert.Contains(server.Requests, request => request.Contains("status=PreLaunch", StringComparison.Ordinal));
    }

    [Fact]
    public async Task GetCurrentRatesAsync_Instruments_ReadsAssetTypeFromSymbolType()
    {
        await using var server = CreateServer();
        var cases = new (string Symbol, string SymbolType, AssetType Expected)[]
        {
            ("BTCUSDT", "", AssetType.Crypto), ("AEONUSDT", "innovation", AssetType.Crypto),
            ("AAPLUSDT", "stock", AssetType.Stock), ("ARKKUSDT", "ETF", AssetType.Stock),
            ("XAUUSDT", "commodity", AssetType.Commodity), ("EURUSDUSDT", "forex", AssetType.Other),
        };
        var next = GatewayAssertions.NextFundingTime.ToUnixTimeMilliseconds();
        server.Respond("/v5/market/tickers", "{\"retCode\":0,\"retMsg\":\"OK\",\"result\":{\"category\":\"linear\",\"list\":[" +
            string.Join(",", cases.Select(item =>
                $"{{\"symbol\":\"{item.Symbol}\",\"markPrice\":\"10\",\"fundingRate\":\"0.001\",\"nextFundingTime\":\"{next}\",\"fundingIntervalHour\":\"8\",\"bid1Price\":\"9\",\"ask1Price\":\"10\"}}")) +
            "]},\"time\":0}");
        server.Respond("/v5/market/instruments-info",
            Instruments("", cases.Select(item => (item.Symbol, "Trading", 0L, item.SymbolType)).ToArray()));

        var result = await CreateGateway(server).GetCurrentRatesAsync(TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess, result.Error?.Code);
        var types = result.Value!.Rates.ToDictionary(rate => rate.Symbol.Value, rate => rate.AssetType);
        Assert.All(cases, item => Assert.Equal(item.Expected, types[item.Symbol[..^4] + "-USDT"]));
    }

    [Theory]
    [InlineData("0", true)]
    [InlineData(null, false)]
    public async Task GetCurrentRatesAsync_PreservesZeroAndMissingFunding(string? rawRate, bool hasFunding)
    {
        await using var server = CreateServer();
        var fundingJson = rawRate is null ? "null" : $"\"{rawRate}\"";
        server.Respond("/v5/market/tickers", $$"""
            {"retCode":0,"retMsg":"OK","result":{"category":"linear","list":[{"symbol":"BTCUSDT","markPrice":"100","indexPrice":"99","fundingRate":{{fundingJson}},"nextFundingTime":"{{GatewayAssertions.NextFundingTime.ToUnixTimeMilliseconds()}}","fundingIntervalHour":"8","bid1Price":"99","ask1Price":"100"}]},"time":{{GatewayAssertions.ObservedOnUtc.ToUnixTimeMilliseconds()}}}
            """);

        var result = await CreateGateway(server).GetCurrentRatesAsync(TestContext.Current.CancellationToken);
        Assert.True(result.IsSuccess, result.Error?.Code);
        var rate = Assert.Single(result.Value!.Rates);
        Assert.Equal(hasFunding ? 0m : (decimal?)null, rate.FundingRate);
    }

    [Fact]
    public async Task GetHistoricalRatesAsync_FullPage_ReadsOlderPagesUntilShortPage()
    {
        const string path = "/v5/market/funding/history";
        var to = GatewayAssertions.FundingTime;
        await using var server = CreateServer();
        server.RespondInOrder(path, Page(to, 0, 200), Page(to, 200, 5));

        var result = await CreateGateway(server).GetHistoricalRatesAsync(
            new HistoricalRatesRequest(ExchangeId.Parse("Bybit"), Symbol.Create("BTC-USDT"), to.AddDays(-30), to),
            TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess, result.Error?.Code);
        Assert.Equal(205, result.Value!.Count);
        Assert.Equal(to.AddHours(-204), result.Value[0].FundingTime);
        Assert.Equal(to, result.Value[^1].FundingTime);
        Assert.Equal(2, server.CountRequests(path));
        Assert.Contains(server.Requests, request =>
            request.Contains($"endTime={to.AddHours(-199).AddMilliseconds(-1).ToUnixTimeMilliseconds()}", StringComparison.Ordinal));
        Assert.All(server.Requests, request => Assert.Contains("limit=200", request));

        // Records newest first, one per hour, starting `skip` hours before `to`.
        static string Page(DateTimeOffset to, int skip, int count) =>
            "{\"retCode\":0,\"result\":{\"category\":\"linear\",\"list\":[" + string.Join(",", Enumerable.Range(skip, count).Select(hour =>
                $"{{\"symbol\":\"BTCUSDT\",\"fundingRate\":\"0.001\",\"fundingRateTimestamp\":\"{to.AddHours(-hour).ToUnixTimeMilliseconds()}\"}}")) + "]}}";
    }

    [Fact]
    public async Task GetHistoricalRatesAsync_UsesRequestedDateRange()
    {
        const string path = "/v5/market/funding/history";
        var from = GatewayAssertions.FundingTime;
        var to = GatewayAssertions.NextFundingTime;
        await using var server = CreateServer();
        server.Respond(path, $$"""
            {
              "retCode":0,
              "result":{"category":"linear","list":[
                {"symbol":"BTCUSDT","fundingRate":"0.001","fundingRateTimestamp":"{{from.ToUnixTimeMilliseconds()}}"},
                {"symbol":"BTCUSDT","fundingRate":"0.002","fundingRateTimestamp":"{{to.ToUnixTimeMilliseconds()}}"}
              ]}
            }
            """);

        var gateway = CreateGateway(server);
        var symbol = Symbol.Create("BTC-USDT");
        var request = new HistoricalRatesRequest(gateway.Exchange, symbol, from, to);
        var result = await gateway.GetHistoricalRatesAsync(request, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess, result.Error?.Code);
        Assert.Equal(
            [
                new HistoricalRatePoint(gateway.Exchange, symbol, 0.001m, from, GatewayAssertions.ObservedOnUtc),
                new HistoricalRatePoint(gateway.Exchange, symbol, 0.002m, to, GatewayAssertions.ObservedOnUtc)
            ],
            result.Value!);
        var target = Assert.Single(server.Requests);
        Assert.StartsWith(path, target);
        Assert.Contains($"startTime={from.ToUnixTimeMilliseconds()}", target);
        Assert.Contains($"endTime={to.ToUnixTimeMilliseconds()}", target);
    }

    [Fact]
    public async Task GetCurrentRatesAsync_Http429_ReturnsExchangeRateLimited()
    {
        await using var server = CreateServer();
        server.Respond("/v5/market/tickers", "{\"retCode\":10006,\"retMsg\":\"Too many requests\",\"result\":{},\"retExtInfo\":{},\"time\":0}",
            HttpStatusCode.TooManyRequests);

        await GatewayAssertions.RateLimitedAsync(CreateGateway(server));
    }

    [Theory]
    [InlineData(200, "{error:The Amazon CloudFront distribution is configured to block access from your country}", "Exchange.GeoRestricted")]
    [InlineData(403, "{error:The Amazon CloudFront distribution is configured to block access from your country}", "Exchange.GeoRestricted")]
    [InlineData(403, "Access denied", "Exchange.AccessDenied")]
    [InlineData(403, "access too frequent", "Exchange.RateLimited")]
    [InlineData(200, "{\"retCode\":10006,\"retMsg\":\"Limit reached\",\"result\":{}}", "Exchange.RateLimited")]
    [InlineData(403, "{\"retCode\":10006,\"retMsg\":\"Limit reached\",\"result\":{}}", "Exchange.RateLimited")]
    [InlineData(200, "{\"retCode\":10001,\"retMsg\":\"params error: Symbol Invalid\",\"result\":{}}", "Exchange.InvalidRequest")]
    [InlineData(200, "not-json-private-body", "Exchange.InvalidResponse")]
    [InlineData(503, "Service unavailable", "Exchange.UpstreamUnavailable")]
    public async Task GetCurrentRatesAsync_Failure_ReturnsStableCodeWithoutExposingResponseBody(int status, string body, string expected)
    {
        await using var server = CreateServer();
        server.Respond("/v5/market/tickers", body, (HttpStatusCode)status);
        var logger = new TestLogger<BybitExchangeGateway>();
        var result = await CreateGateway(server, logger).GetCurrentRatesAsync(TestContext.Current.CancellationToken);
        Assert.Equal(expected, result.Error?.Code);
        Assert.Equal("The exchange request could not be completed.", result.Error?.Description);
        Assert.Single(logger.Levels, level => level == LogLevel.Warning);
        var entry = Assert.Single(logger.Events, e => e.ContainsKey("HttpStatusCode"));
        Assert.Equal(status, entry["HttpStatusCode"]);
        Assert.False(string.IsNullOrWhiteSpace(entry["Reason"]?.ToString()));
        Assert.DoesNotContain("not-json-private-body", entry["Reason"]?.ToString() ?? "");
        if (expected == "Exchange.GeoRestricted")
            Assert.Equal("Access blocked for the request's country or region", entry["Reason"]);
    }

    [Fact]
    public async Task GetOrderBookAsync_ValidPayload_MapsLinearBook()
    {
        await using var server = CreateServer();
        server.Respond("/v5/market/orderbook", """
            {"retCode":0,"retMsg":"OK","result":{"s":"BTCUSDT","b":[["99.9","1.5"]],"a":[["100.1","3"]],"ts":1788782400000,"u":1,"seq":1,"cts":1788782400000},"retExtInfo":{},"time":1788782400000}
            """);

        var result = await CreateGateway(server).GetOrderBookAsync(Symbol.Create("BTC-USDT"), TestContext.Current.CancellationToken);

        Assert.Equal(new OrderBookLevel(99.9m, 1.5m), Assert.Single(result.Value!.Bids));
        Assert.Equal(new OrderBookLevel(100.1m, 3m), Assert.Single(result.Value!.Asks));
    }

    private static StubHttpServer CreateServer()
    {
        var server = new StubHttpServer();
        server.Respond("/v5/market/instruments-info", Instruments("", ("BTCUSDT", "Trading", 0)));
        server.Start();
        return server;
    }

    /// <summary>A page of linear instruments: symbol, status and delivery time in Unix milliseconds.</summary>
    private static string Instruments(string nextCursor, params (string Symbol, string Status, long DeliveryTime)[] symbols) =>
        Instruments(nextCursor, symbols.Select(item => (item.Symbol, item.Status, item.DeliveryTime, "")).ToArray());

    /// <summary>A page of linear instruments with the symbolType of each.</summary>
    private static string Instruments(string nextCursor, params (string Symbol, string Status, long DeliveryTime, string SymbolType)[] symbols) =>
        "{\"retCode\":0,\"retMsg\":\"OK\",\"result\":{\"category\":\"linear\",\"nextPageCursor\":\"" + nextCursor + "\",\"list\":[" +
        string.Join(",", symbols.Select(item =>
            $"{{\"symbol\":\"{item.Symbol}\",\"symbolType\":\"{item.SymbolType}\",\"contractType\":\"LinearPerpetual\",\"status\":\"{item.Status}\",\"baseCoin\":\"BTC\",\"quoteCoin\":\"USDT\",\"launchTime\":\"1585526400000\",\"deliveryTime\":\"{item.DeliveryTime}\",\"fundingInterval\":480,\"settleCoin\":\"USDT\"}}")) +
        "]},\"time\":0}";

    private static BybitExchangeGateway CreateGateway(StubHttpServer server, ILogger<BybitExchangeGateway>? logger = null)
    {
        var address = server.BaseAddress.ToString().TrimEnd('/');
        var environment = BybitEnvironment.CreateCustom("test", address, address);
        var client = new BybitRestClient(
            null,
            null,
            Options.Create(new BybitRestOptions
            {
                Environment = environment,
                RateLimiterEnabled = false,
                OutputOriginalData = true
            }));

        return new BybitExchangeGateway(
            client,
            new InstrumentCatalogCache(TimeProvider.System, new TestLogger<InstrumentCatalogCache>()),
            new BybitForecastHold(),
            new FakeTimeProvider(GatewayAssertions.ObservedOnUtc),
            logger ?? new TestLogger<BybitExchangeGateway>());
    }
}
