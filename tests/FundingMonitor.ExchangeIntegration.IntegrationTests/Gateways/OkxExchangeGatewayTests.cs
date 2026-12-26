using Microsoft.Extensions.Logging;
using System.Net;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.ExchangeIntegration.Gateways;
using FundingMonitor.ExchangeIntegration.IntegrationTests.Infrastructure;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using OKX.Net;
using OKX.Net.Clients;
using OKX.Net.Objects.Options;
using Xunit;

namespace FundingMonitor.ExchangeIntegration.IntegrationTests.Gateways;

public sealed class OkxExchangeGatewayTests
{
    [Fact]
    public async Task GetCurrentRatesAsync_ValidPayload_MapsExchangeSymbolRateAndPrices()
    {
        await using var server = CreateServer();
        ConfigureCurrent(server);

        var rate = await GatewayAssertions.CurrentMapsAsync(CreateGateway(server), server, "/api/v5/public/instruments");
        Assert.Equal(5, server.Requests.Count);
        Assert.DoesNotContain(server.Requests, path => path.Contains("index-tickers"));
        // volCcy24h is in coins: 5 BTC at the last price of 100.
        Assert.Equal(500m, rate.Volume24hUsd);
        Assert.Equal(1000m, rate.OpenInterestUsd);
        Assert.Equal(0.01m, rate.FundingRateCap);
        Assert.Equal(-0.01m, rate.FundingRateFloor);
        Assert.Contains("/api/v5/public/funding-rate?instId=ANY", server.Requests);
        Assert.Null(rate.DelistingOnUtc);
    }

    [Fact]
    public async Task GetCurrentRatesAsync_Instruments_ReadsAssetTypeFromCategoryAndPreMarketRule()
    {
        await using var server = CreateServer();
        ConfigureCurrent(server);
        var cases = new (string Coin, string Category, string RuleType, AssetType Expected)[]
        {
            ("BTC", "1", "normal", AssetType.Crypto), ("AAPL", "3", "normal", AssetType.Stock),
            ("OPENAI", "3", "pre_market", AssetType.Other), ("XAU", "4", "normal", AssetType.Commodity),
            ("EURUSD", "5", "normal", AssetType.Other),
        };
        var next = GatewayAssertions.NextFundingTime;
        server.Respond("/api/v5/public/instruments", "{\"code\":\"0\",\"msg\":\"\",\"data\":[" + string.Join(",", cases.Select(item =>
            $"{{\"instType\":\"SWAP\",\"instId\":\"{item.Coin}-USDT-SWAP\",\"ctType\":\"linear\",\"settleCcy\":\"USDT\",\"instCategory\":\"{item.Category}\",\"ruleType\":\"{item.RuleType}\",\"expTime\":\"\",\"state\":\"live\"}}")) + "]}");
        server.Respond("/api/v5/public/funding-rate", "{\"code\":\"0\",\"msg\":\"\",\"data\":[" + string.Join(",", cases.Select(item =>
            $"{{\"instType\":\"SWAP\",\"instId\":\"{item.Coin}-USDT-SWAP\",\"fundingRate\":\"0.001\",\"fundingTime\":\"{next.ToUnixTimeMilliseconds()}\",\"nextFundingTime\":\"{next.AddHours(8).ToUnixTimeMilliseconds()}\",\"ts\":\"0\"}}")) + "]}");

        var result = await CreateGateway(server).GetCurrentRatesAsync(TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess, result.Error?.Code);
        var types = result.Value!.Rates.ToDictionary(rate => rate.Symbol.Value, rate => rate.AssetType);
        Assert.All(cases, item => Assert.Equal(item.Expected, types[item.Coin + "-USDT"]));
    }

    [Fact]
    public async Task GetCurrentRatesAsync_Instruments_DropsNotLiveSwapsAndReadsExpiry()
    {
        await using var server = CreateServer();
        ConfigureCurrent(server);
        var delisting = new DateTimeOffset(2026, 9, 9, 9, 0, 0, TimeSpan.Zero);
        var next = GatewayAssertions.NextFundingTime;
        server.Respond("/api/v5/public/instruments", $$"""
            {"code":"0","msg":"","data":[
              {"instType":"SWAP","instId":"BTC-USDT-SWAP","ctType":"linear","settleCcy":"USDT","expTime":"{{delisting.ToUnixTimeMilliseconds()}}","state":"live"},
              {"instType":"SWAP","instId":"EWY-USDT-SWAP","ctType":"linear","settleCcy":"USDT","expTime":"","state":"rebase"}]}
            """);
        server.Respond("/api/v5/public/funding-rate", $$"""
            {"code":"0","msg":"","data":[
              {"instType":"SWAP","instId":"BTC-USDT-SWAP","fundingRate":"0.001","fundingTime":"{{next.ToUnixTimeMilliseconds()}}","nextFundingTime":"{{next.AddHours(8).ToUnixTimeMilliseconds()}}","ts":"0"},
              {"instType":"SWAP","instId":"EWY-USDT-SWAP","fundingRate":"0.001","fundingTime":"{{next.ToUnixTimeMilliseconds()}}","nextFundingTime":"{{next.AddHours(8).ToUnixTimeMilliseconds()}}","ts":"0"}]}
            """);

        var result = await CreateGateway(server).GetCurrentRatesAsync(TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess, result.Error?.Code);
        var rate = Assert.Single(result.Value!.Rates);
        Assert.Equal(Symbol.Create("BTC-USDT"), rate.Symbol);
        Assert.Equal(delisting, rate.DelistingOnUtc);
        Assert.Equal([Symbol.Create("BTC-USDT")], result.Value!.TradingSymbols!);
    }

    [Fact]
    public async Task GetHistoricalRatesAsync_ValidPayload_MapsFundingTimeAndCollectedTime()
    {
        await using var server = CreateServer();
        server.Respond("/api/v5/public/funding-rate-history", $$"""
            {"code":"0","msg":"","data":[{"instType":"SWAP","instId":"BTC-USDT-SWAP","fundingRate":"0.001","fundingTime":"{{GatewayAssertions.FundingTime.ToUnixTimeMilliseconds()}}","method":"actual","formulaType":"withRate","realizedRate":"0.001"}]}
            """);

        await GatewayAssertions.HistoryMapsAsync(CreateGateway(server), server, "/api/v5/public/funding-rate-history");
    }

    [Fact]
    public async Task GetHistoricalRatesAsync_FullPage_ReadsOlderPagesUntilShortPage()
    {
        const string path = "/api/v5/public/funding-rate-history";
        var to = GatewayAssertions.FundingTime;
        await using var server = CreateServer();
        server.RespondInOrder(path, Page(to, 0, 100), Page(to, 100, 20));

        var result = await CreateGateway(server).GetHistoricalRatesAsync(
            new HistoricalRatesRequest(ExchangeId.Parse("OKX"), Symbol.Create("BTC-USDT"), to.AddDays(-30), to),
            TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess, result.Error?.Code);
        Assert.Equal(120, result.Value!.Count);
        Assert.Equal(to.AddHours(-119), result.Value[0].FundingTime);
        Assert.Equal(to, result.Value[^1].FundingTime);
        Assert.Equal(2, server.CountRequests(path));
        Assert.Contains(server.Requests, request =>
            request.Contains($"after={to.AddHours(-99).AddMilliseconds(-1).ToUnixTimeMilliseconds()}", StringComparison.Ordinal));

        // Records newest first, one per hour, starting `skip` hours before `to`.
        static string Page(DateTimeOffset to, int skip, int count) =>
            "{\"code\":\"0\",\"msg\":\"\",\"data\":[" + string.Join(",", Enumerable.Range(skip, count).Select(hour =>
                $"{{\"instType\":\"SWAP\",\"instId\":\"BTC-USDT-SWAP\",\"fundingRate\":\"0.001\",\"fundingTime\":\"{to.AddHours(-hour).ToUnixTimeMilliseconds()}\",\"method\":\"actual\",\"formulaType\":\"withRate\",\"realizedRate\":\"0.001\"}}")) + "]}";
    }

    [Fact]
    public async Task GetCurrentRatesAsync_Http429_ReturnsExchangeRateLimited()
    {
        await using var server = CreateServer();
        ConfigureCurrent(server);
        server.Respond("/api/v5/public/instruments", "{\"code\":\"50011\",\"msg\":\"Too many requests\",\"data\":[]}",
            HttpStatusCode.TooManyRequests);

        await GatewayAssertions.RateLimitedAsync(CreateGateway(server));
    }

    [Fact]
    public async Task GetCurrentRatesAsync_TickerFailure_PreservesFundingWithoutQuotes()
    {
        await using var server = CreateServer();
        ConfigureCurrent(server);
        server.Respond("/api/v5/market/tickers", "{}", HttpStatusCode.ServiceUnavailable);
        var logger = new TestLogger<OkxExchangeGateway>();
        var result = await CreateGateway(server, logger).GetCurrentRatesAsync(TestContext.Current.CancellationToken);
        Assert.True(result.IsSuccess, result.Error?.Code);
        var rate = Assert.Single(result.Value!.Rates);
        Assert.Equal(0.001m, rate.FundingRate);
        Assert.Null(rate.BidPrice);
        Assert.Null(rate.AskPrice);
        Assert.Null(rate.Volume24hUsd);
        Assert.Equal(1000m, rate.OpenInterestUsd);
        Assert.Single(logger.Levels, level => level == LogLevel.Warning);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("[{\"instType\":\"SWAP\",\"instId\":\"BTC-USDT-SWAP\",\"markPx\":\"\",\"ts\":\"0\"}]")]
    [InlineData("[{\"instType\":\"SWAP\",\"instId\":\"BTC-USDT-SWAP\",\"markPx\":\"0\",\"ts\":\"0\"}]")]
    public async Task GetCurrentRatesAsync_NoMarkPrice_IsNullNotZero(string markPrices)
    {
        await using var server = CreateServer();
        ConfigureCurrent(server);
        server.Respond("/api/v5/public/mark-price", $"{{\"code\":\"0\",\"msg\":\"\",\"data\":{markPrices}}}");

        var result = await CreateGateway(server).GetCurrentRatesAsync(TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess, result.Error?.Code);
        var rate = Assert.Single(result.Value!.Rates);
        Assert.Null(rate.MarkPrice);
        Assert.Equal(0.001m, rate.FundingRate);
    }

    [Fact]
    public async Task GetOrderBookAsync_QuantityInContracts_IsConvertedToCoins()
    {
        await using var server = CreateServer();
        ConfigureCurrent(server);
        server.Respond("/api/v5/market/books", """
            {"code":"0","msg":"","data":[{"asks":[["100.1","300","0","2"]],"bids":[["99.9","150","0","1"]],"ts":"1788782400000"}]}
            """);

        var result = await CreateGateway(server).GetOrderBookAsync(Symbol.Create("BTC-USDT"), TestContext.Current.CancellationToken);

        // ctVal of BTC-USDT-SWAP is 0.01 BTC.
        Assert.Equal(new OrderBookLevel(99.9m, 1.5m), Assert.Single(result.Value!.Bids));
        Assert.Equal(new OrderBookLevel(100.1m, 3m), Assert.Single(result.Value!.Asks));
    }

    [Fact]
    public async Task GetOrderBookAsync_ContractSizeChanged_UsesTheSizeOfTheLastInstrumentList()
    {
        await using var server = CreateServer();
        ConfigureCurrent(server);
        server.Respond("/api/v5/market/books", """
            {"code":"0","msg":"","data":[{"asks":[["100.1","300","0","2"]],"bids":[["99.9","150","0","1"]],"ts":"1788782400000"}]}
            """);
        var gateway = CreateGateway(server);
        var token = TestContext.Current.CancellationToken;
        // A symbol of its own: contract sizes are shared by all gateways of the process.
        var symbol = Symbol.Create("REBASED-USDT");

        server.Respond("/api/v5/public/instruments", Instrument("1"));
        await gateway.GetCurrentRatesAsync(token);
        Assert.Equal(150m, Assert.Single((await gateway.GetOrderBookAsync(symbol, token)).Value!.Bids).Quantity);

        server.Respond("/api/v5/public/instruments", Instrument("0.1"));
        await gateway.GetCurrentRatesAsync(token);
        Assert.Equal(15m, Assert.Single((await gateway.GetOrderBookAsync(symbol, token)).Value!.Bids).Quantity);
        Assert.Equal(2, server.CountRequests("/api/v5/public/instruments"));

        static string Instrument(string contractValue) =>
            $"{{\"code\":\"0\",\"msg\":\"\",\"data\":[{{\"instType\":\"SWAP\",\"instId\":\"REBASED-USDT-SWAP\",\"settleCcy\":\"USDT\",\"ctVal\":\"{contractValue}\",\"ctType\":\"linear\",\"expTime\":\"\",\"state\":\"live\"}}]}}";
    }

    private static StubHttpServer CreateServer()
    {
        var server = new StubHttpServer();
        server.Start();
        return server;
    }

    private static void ConfigureCurrent(StubHttpServer server)
    {
        server.Respond("/api/v5/public/instruments", """
            {"code":"0","msg":"","data":[{"instType":"SWAP","instId":"BTC-USDT-SWAP","uly":"BTC-USDT","instFamily":"BTC-USDT","category":"1","baseCcy":"","quoteCcy":"","settleCcy":"USDT","ctVal":"0.01","ctMult":"1","ctValCcy":"BTC","optType":"","stk":"","listTime":"0","expTime":"","lever":"100","tickSz":"0.1","lotSz":"1","minSz":"1","ctType":"linear","alias":"","state":"live","maxLmtSz":"","maxMktSz":"","maxTwapSz":"","maxIcebergSz":"","maxTriggerSz":"","maxStopSz":""}]}
            """);
        server.Respond("/api/v5/market/tickers", """
            {"code":"0","msg":"","data":[{"instType":"SWAP","instId":"BTC-USDT-SWAP","bidPx":"99","askPx":"100","last":"100","vol24h":"500","volCcy24h":"5","ts":"1788782400000"}]}
            """);
        server.Respond("/api/v5/public/open-interest", """
            {"code":"0","msg":"","data":[{"instType":"SWAP","instId":"BTC-USDT-SWAP","oi":"1000","oiCcy":"10","oiUsd":"1000","ts":"1788782400000"}]}
            """);
        server.Respond("/api/v5/public/mark-price", $$"""
            {"code":"0","msg":"","data":[{"instType":"SWAP","instId":"BTC-USDT-SWAP","markPx":"100","ts":"{{GatewayAssertions.ObservedOnUtc.ToUnixTimeMilliseconds()}}"}]}
            """);
        server.Respond("/api/v5/public/funding-rate", $$"""
            {"code":"0","msg":"","data":[{"instType":"SWAP","instId":"BTC-USDT-SWAP","method":"current_period","formulaType":"withRate","fundingRate":"0.001","fundingTime":"{{GatewayAssertions.NextFundingTime.ToUnixTimeMilliseconds()}}","nextFundingTime":"{{GatewayAssertions.NextFundingTime.AddHours(8).ToUnixTimeMilliseconds()}}","minFundingRate":"-0.01","maxFundingRate":"0.01","settFundingRate":"0.001","settState":"settled","ts":"{{GatewayAssertions.ObservedOnUtc.ToUnixTimeMilliseconds()}}"}]}
            """);
    }

    private static OkxExchangeGateway CreateGateway(StubHttpServer server, ILogger<OkxExchangeGateway>? logger = null)
    {
        var address = server.BaseAddress.ToString().TrimEnd('/');
        var environment = OKXEnvironment.CreateCustom("test", address, address);
        var client = new OKXRestClient(
            null,
            null,
            Options.Create(new OKXRestOptions
            {
                Environment = environment,
                RateLimiterEnabled = false
            }));

        return new OkxExchangeGateway(
            client,
            new FakeTimeProvider(GatewayAssertions.ObservedOnUtc),
            logger ?? new TestLogger<OkxExchangeGateway>());
    }
}
