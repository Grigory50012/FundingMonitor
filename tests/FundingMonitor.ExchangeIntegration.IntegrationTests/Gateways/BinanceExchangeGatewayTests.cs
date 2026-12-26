using Microsoft.Extensions.Logging;
using System.Net;
using Binance.Net;
using Binance.Net.Clients;
using Binance.Net.Objects.Options;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.ExchangeIntegration.Gateways;
using FundingMonitor.ExchangeIntegration.IntegrationTests.Infrastructure;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace FundingMonitor.ExchangeIntegration.IntegrationTests.Gateways;

public sealed class BinanceExchangeGatewayTests
{
    [Fact]
    public async Task GetCurrentRatesAsync_ValidPayload_MapsExchangeSymbolRateAndPrices()
    {
        await using var server = CreateServer();
        ConfigureCurrent(server);

        var rate = await GatewayAssertions.CurrentMapsAsync(CreateGateway(server), server, "/fapi/v1/premiumIndex");
        // Open interest is read in the background, one symbol per request.
        Assert.Equal(5, server.Requests.Count(path => !path.StartsWith("/fapi/v1/openInterest", StringComparison.Ordinal)));
        Assert.Contains("/fapi/v1/ticker/bookTicker", server.Requests);
        Assert.Contains("/fapi/v1/ticker/24hr", server.Requests);
        Assert.Equal(5000m, rate.Volume24hUsd);
        Assert.Equal(0.01m, rate.FundingRateCap);
        Assert.Equal(-0.01m, rate.FundingRateFloor);
        Assert.Null(rate.DelistingOnUtc);
    }

    [Fact]
    public async Task GetCurrentRatesAsync_OpenInterest_AppearsAfterBackgroundRefresh()
    {
        await using var server = CreateServer();
        ConfigureCurrent(server);
        var cache = new BinanceMarketDataCache(TimeProvider.System, NullLogger<BinanceMarketDataCache>.Instance);
        var gateway = CreateGateway(server, cache: cache);

        var first = await gateway.GetCurrentRatesAsync(TestContext.Current.CancellationToken);
        Assert.Null(Assert.Single(first.Value!.Rates).OpenInterestUsd);

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (cache.Get("BTCUSDT") is null && DateTime.UtcNow < deadline)
            await Task.Delay(20, TestContext.Current.CancellationToken);

        var second = await gateway.GetCurrentRatesAsync(TestContext.Current.CancellationToken);
        // 3 BTC at the mark price of 100.
        Assert.Equal(300m, Assert.Single(second.Value!.Rates).OpenInterestUsd);
    }

    [Fact]
    public async Task GetCurrentRatesAsync_Volume_IsReadAtMostOnceAMinute()
    {
        await using var server = CreateServer();
        ConfigureCurrent(server);
        var cache = new BinanceMarketDataCache(new FakeTimeProvider(GatewayAssertions.ObservedOnUtc),
            NullLogger<BinanceMarketDataCache>.Instance);
        var gateway = CreateGateway(server, cache: cache);

        await gateway.GetCurrentRatesAsync(TestContext.Current.CancellationToken);
        var second = await gateway.GetCurrentRatesAsync(TestContext.Current.CancellationToken);

        // ticker/24hr costs weight 40 of Binance's 2400 a minute; the second cycle uses the cached volume.
        Assert.Single(server.Requests, path => path.StartsWith("/fapi/v1/ticker/24hr", StringComparison.Ordinal));
        Assert.Equal(5000m, Assert.Single(second.Value!.Rates).Volume24hUsd);
    }

    [Fact]
    public async Task GetCurrentRatesAsync_ZeroFundingAndNoSettlementEstimate_KeepsPerpetual()
    {
        await using var server = CreateServer();
        ConfigureCurrent(server);
        server.Respond("/fapi/v1/premiumIndex", $$"""
            [{"symbol":"BTCUSDT","markPrice":"100","indexPrice":"99","estimatedSettlePrice":"0","lastFundingRate":"0","nextFundingTime":{{GatewayAssertions.NextFundingTime.ToUnixTimeMilliseconds()}},"time":{{GatewayAssertions.ObservedOnUtc.ToUnixTimeMilliseconds()}}}]
            """);

        var result = await CreateGateway(server).GetCurrentRatesAsync(TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess, result.Error?.Code);
        Assert.Equal(0m, Assert.Single(result.Value!.Rates).FundingRate);
    }

    [Fact]
    public async Task GetHistoricalRatesAsync_ValidPayload_MapsFundingTimeAndCollectedTime()
    {
        await using var server = CreateServer();
        server.Respond("/fapi/v1/fundingRate", $$"""
            [{"symbol":"BTCUSDT","fundingRate":"0.001","fundingTime":{{GatewayAssertions.FundingTime.ToUnixTimeMilliseconds()}},"markPrice":"100"}]
            """);

        await GatewayAssertions.HistoryMapsAsync(CreateGateway(server), server, "/fapi/v1/fundingRate");
    }

    [Fact]
    public async Task GetHistoricalRatesAsync_SpecialRateType_MarksOneOffRate()
    {
        await using var server = CreateServer();
        // EWY, 15.12: the regular payment and a dividend charged a second later (checked 19.12).
        server.Respond("/fapi/v1/fundingRate", """
            [{"symbol":"EWYUSDT","fundingTime":1797296400001,"fundingRate":"-0.00019980","markPrice":"139.01","rateType":"Regular"},
             {"symbol":"EWYUSDT","fundingTime":1797296401002,"fundingRate":"-0.11567000","markPrice":"139.03","rateType":"Special"}]
            """);
        var gateway = CreateGateway(server);
        var request = new HistoricalRatesRequest(gateway.Exchange, Symbol.Create("EWY-USDT"),
            DateTimeOffset.FromUnixTimeMilliseconds(1797292800000), DateTimeOffset.FromUnixTimeMilliseconds(1797300000000));

        var result = await gateway.GetHistoricalRatesAsync(request, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal([(-0.0001998m, false), (-0.11567m, true)], result.Value!.Select(point => (point.FundingRate, point.IsSpecial)));
    }

    [Fact]
    public async Task GetCurrentRatesAsync_Http429_ReturnsExchangeRateLimited()
    {
        await using var server = CreateServer();
        server.Respond("/fapi/v1/premiumIndex", "{\"code\":-1003,\"msg\":\"Too many requests\"}",
            HttpStatusCode.TooManyRequests);
        server.Respond("/fapi/v1/fundingInfo", "[]");

        await GatewayAssertions.RateLimitedAsync(CreateGateway(server));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "{\"code\":-2015,\"msg\":\"Invalid API-key\"}", "Exchange.Authentication")]
    [InlineData(HttpStatusCode.Forbidden, "{\"code\":0,\"msg\":\"Service unavailable from a restricted location\"}", "Exchange.GeoRestricted")]
    public async Task GetHistoricalRatesAsync_HttpFailure_ReturnsStableCode(
        HttpStatusCode status, string payload, string expectedCode)
    {
        await using var server = CreateServer();
        server.Respond("/fapi/v1/fundingRate", payload, status);
        var gateway = CreateGateway(server);
        var request = new HistoricalRatesRequest(gateway.Exchange, Symbol.Create("BTC-USDT"),
            GatewayAssertions.FundingTime.AddDays(-1), GatewayAssertions.FundingTime.AddDays(1));

        var result = await gateway.GetHistoricalRatesAsync(request, TestContext.Current.CancellationToken);

        Assert.False(result.IsSuccess);
        Assert.Equal(expectedCode, result.Error!.Code);
        Assert.True(server.ReceivedPath("/fapi/v1/fundingRate"));
    }

    [Fact]
    public async Task GetAllHistoricalRatesAsync_FullPage_ContinuesFromItsLastTimeWithoutDuplicates()
    {
        const string path = "/fapi/v1/fundingRate";
        var time = GatewayAssertions.FundingTime;
        await using var server = CreateServer();
        // The page ends between payments of one moment: the next one repeats that moment.
        server.RespondInOrder(path,
            Page([.. Enumerable.Range(0, 999).Select(index => ($"A{index}USDT", 0)), ("LASTUSDT", 5)]),
            Page([("LASTUSDT", 5), ("NEXTUSDT", 5), ("BTCUSDC", 5)]));

        var result = await CreateGateway(server).GetAllHistoricalRatesAsync(
            time.AddMinutes(-1), time.AddMinutes(1), TestContext.Current.CancellationToken);

        Assert.Equal(1001, result!.Value!.Count);
        Assert.Contains(result.Value, point => point.Symbol == Symbol.Create("NEXT-USDT"));
        Assert.Equal(2, server.CountRequests(path));
        Assert.DoesNotContain(server.Requests, request => request.Contains("symbol="));
        Assert.Contains(server.Requests, request =>
            request.Contains($"startTime={time.AddMilliseconds(5).ToUnixTimeMilliseconds()}"));

        string Page((string Symbol, int Milliseconds)[] items) => "[" + string.Join(",", items.Select(item =>
            $"{{\"symbol\":\"{item.Symbol}\",\"fundingTime\":{time.AddMilliseconds(item.Milliseconds).ToUnixTimeMilliseconds()},\"fundingRate\":\"0.001\",\"markPrice\":\"1\",\"rateType\":\"Regular\"}}")) + "]";
    }

    [Fact]
    public async Task GetCurrentRatesAsync_FundingInfoFails_ReusesLastIntervalsForAnHour()
    {
        await using var server = CreateServer();
        ConfigureCurrent(server);
        var time = new FakeTimeProvider(GatewayAssertions.ObservedOnUtc);
        var cache = new BinanceMarketDataCache(time, NullLogger<BinanceMarketDataCache>.Instance);
        var gateway = CreateGateway(server, cache: cache);
        var token = TestContext.Current.CancellationToken;
        Assert.Single((await gateway.GetCurrentRatesAsync(token)).Value!.Rates);

        server.Respond("/fapi/v1/fundingInfo", "[]", HttpStatusCode.ServiceUnavailable);
        time.Advance(TimeSpan.FromMinutes(30));
        var rate = Assert.Single((await gateway.GetCurrentRatesAsync(token)).Value!.Rates);
        Assert.Equal(8, rate.FundingIntervalHours);
        Assert.Equal(0.01m, rate.FundingRateCap);

        time.Advance(BinanceMarketDataCache.FundingInfoMaxAge);
        Assert.Empty((await gateway.GetCurrentRatesAsync(token)).Value!.Rates);
    }

    [Fact]
    public async Task GetCurrentRatesAsync_Instruments_DropsStoppedSymbolsAndReadsDelisting()
    {
        await using var server = CreateServer();
        ConfigureCurrent(server);
        var delisting = new DateTimeOffset(2026, 9, 9, 9, 0, 0, TimeSpan.Zero);
        var next = GatewayAssertions.NextFundingTime.ToUnixTimeMilliseconds();
        var time = GatewayAssertions.ObservedOnUtc.ToUnixTimeMilliseconds();
        server.Respond("/fapi/v1/premiumIndex", $$"""
            [{"symbol":"BTCUSDT","markPrice":"100","lastFundingRate":"0.001","nextFundingTime":{{next}},"time":{{time}}},
             {"symbol":"ETHUSDT","markPrice":"10","lastFundingRate":"0.001","nextFundingTime":{{next}},"time":{{time}}},
             {"symbol":"SOLUSDT","markPrice":"5","lastFundingRate":"0.001","nextFundingTime":{{next}},"time":{{time}}}]
            """);
        server.Respond("/fapi/v1/fundingInfo", """
            [{"symbol":"BTCUSDT","fundingIntervalHours":8},{"symbol":"ETHUSDT","fundingIntervalHours":8},{"symbol":"SOLUSDT","fundingIntervalHours":8}]
            """);
        server.Respond("/fapi/v1/exchangeInfo", ExchangeInfo(
            ("BTCUSDT", "TRADING", delisting.ToUnixTimeMilliseconds()),
            ("ETHUSDT", "SETTLING", 1735635600000),
            ("SOLUSDT", "PENDING_TRADING", 4133404800000)));

        var result = await CreateGateway(server).GetCurrentRatesAsync(TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess, result.Error?.Code);
        var rate = Assert.Single(result.Value!.Rates);
        Assert.Equal(Symbol.Create("BTC-USDT"), rate.Symbol);
        Assert.Equal(delisting, rate.DelistingOnUtc);
        Assert.Equal([Symbol.Create("BTC-USDT")], result.Value!.TradingSymbols!);
    }

    [Fact]
    public async Task GetCurrentRatesAsync_Instruments_ReadsAssetTypeFromUnderlyingType()
    {
        await using var server = CreateServer();
        ConfigureCurrent(server);
        var cases = new (string Symbol, string Underlying, string SubTypes, AssetType Expected)[]
        {
            ("BTCUSDT", "COIN", "", AssetType.Crypto),
            ("BTCDOMUSDT", "INDEX", "\"Index\",\"Crypto\"", AssetType.Crypto),
            ("TSLAUSDT", "EQUITY", "\"TradFi\"", AssetType.Stock),
            ("SKHYNIXUSDT", "KR_EQUITY", "\"TradFi\"", AssetType.Stock),
            // The SDK has no TW_EQUITY: the TradFi sub-type tells it is not a coin.
            ("TSMCUSDT", "TW_EQUITY", "\"TradFi\"", AssetType.Stock),
            ("XAUUSDT", "COMMODITY", "\"TradFi\"", AssetType.Commodity),
            ("USDJPYUSDT", "FX", "\"TradFi\"", AssetType.Other),
            ("OPENAIUSDT", "PREMARKET", "\"TradFi\",\"Pre-IPO\"", AssetType.Other),
        };
        var next = GatewayAssertions.NextFundingTime.ToUnixTimeMilliseconds();
        server.Respond("/fapi/v1/premiumIndex", "[" + string.Join(",", cases.Select(item =>
            $"{{\"symbol\":\"{item.Symbol}\",\"markPrice\":\"10\",\"lastFundingRate\":\"0.001\",\"nextFundingTime\":{next},\"time\":{GatewayAssertions.ObservedOnUtc.ToUnixTimeMilliseconds()}}}")) + "]");
        server.Respond("/fapi/v1/fundingInfo", "[" + string.Join(",", cases.Select(item =>
            $"{{\"symbol\":\"{item.Symbol}\",\"fundingIntervalHours\":8}}")) + "]");
        server.Respond("/fapi/v1/exchangeInfo", ExchangeInfo(cases
            .Select(item => (item.Symbol, "TRADING", 4133404800000, item.Underlying, item.SubTypes)).ToArray()));

        var result = await CreateGateway(server).GetCurrentRatesAsync(TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess, result.Error?.Code);
        var types = result.Value!.Rates.ToDictionary(rate => rate.Symbol.Value, rate => rate.AssetType);
        Assert.All(cases, item => Assert.Equal(item.Expected, types[ExchangeCatalog.NormalizeSymbol(ExchangeId.Parse("Binance"), item.Symbol).Value]));
    }

    [Fact]
    public async Task GetCurrentRatesAsync_InstrumentsFail_KeepsEverySymbol()
    {
        await using var server = CreateServer();
        ConfigureCurrent(server);
        server.Respond("/fapi/v1/exchangeInfo", "{}", HttpStatusCode.ServiceUnavailable);

        var result = await CreateGateway(server).GetCurrentRatesAsync(TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess, result.Error?.Code);
        Assert.Null(Assert.Single(result.Value!.Rates).DelistingOnUtc);
        Assert.Null(result.Value!.TradingSymbols);
    }

    [Fact]
    public async Task GetCurrentRatesAsync_Instruments_ReadOncePerRefreshInterval()
    {
        await using var server = CreateServer();
        ConfigureCurrent(server);
        var time = new FakeTimeProvider(GatewayAssertions.ObservedOnUtc);
        var instruments = new InstrumentCatalogCache(time, NullLogger<InstrumentCatalogCache>.Instance);
        var token = TestContext.Current.CancellationToken;

        await CreateGateway(server, instruments: instruments).GetCurrentRatesAsync(token);
        await CreateGateway(server, instruments: instruments).GetCurrentRatesAsync(token);
        Assert.Equal(1, server.CountRequests("/fapi/v1/exchangeInfo"));

        time.Advance(InstrumentCatalogCache.RefreshInterval);
        await CreateGateway(server, instruments: instruments).GetCurrentRatesAsync(token);
        Assert.Equal(2, server.CountRequests("/fapi/v1/exchangeInfo"));
    }

    [Fact]
    public async Task GetCurrentRatesAsync_CancelledByCaller_ThrowsWithoutWarning()
    {
        await using var server = CreateServer();
        ConfigureCurrent(server);
        var logger = new TestLogger<BinanceExchangeGateway>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CreateGateway(server, logger).GetCurrentRatesAsync(cancellation.Token));
        Assert.DoesNotContain(LogLevel.Warning, logger.Levels);
    }

    [Fact]
    public async Task GetCurrentRatesAsync_FundingInfoFails_LogsOneWarning()
    {
        await using var server = CreateServer();
        ConfigureCurrent(server);
        server.Respond("/fapi/v1/fundingInfo", "[]", HttpStatusCode.ServiceUnavailable);
        var logger = new TestLogger<BinanceExchangeGateway>();
        await CreateGateway(server, logger).GetCurrentRatesAsync(TestContext.Current.CancellationToken);
        Assert.Single(logger.Levels, level => level == LogLevel.Warning);
    }

    [Fact]
    public async Task GetOrderBookAsync_ValidPayload_SortsFromBestPriceAndDropsEmptyLevels()
    {
        await using var server = CreateServer();
        server.Respond("/fapi/v1/depth", """
            {"lastUpdateId":1,"E":1788782400000,"T":1788782400000,"bids":[["99.5","2"],["99.9","1"]],"asks":[["100.2","3"],["100","0"],["100.1","4"]]}
            """);

        var result = await CreateGateway(server).GetOrderBookAsync(Symbol.Create("BTC-USDT"), TestContext.Current.CancellationToken);

        var book = result.Value!;
        Assert.Equal([new OrderBookLevel(99.9m, 1m), new OrderBookLevel(99.5m, 2m)], book.Bids);
        Assert.Equal([new OrderBookLevel(100.1m, 4m), new OrderBookLevel(100.2m, 3m)], book.Asks);
        Assert.Equal("BTC-USDT", book.Symbol.Value);
    }

    private static StubHttpServer CreateServer()
    {
        var server = new StubHttpServer();
        server.Start();
        return server;
    }

    private static void ConfigureCurrent(StubHttpServer server)
    {
        server.Respond("/fapi/v1/premiumIndex", $$"""
            [{"symbol":"BTCUSDT","markPrice":"100","indexPrice":"99","estimatedSettlePrice":"1","lastFundingRate":"0.001","interestRate":"0.0001","nextFundingTime":{{GatewayAssertions.NextFundingTime.ToUnixTimeMilliseconds()}},"time":{{GatewayAssertions.ObservedOnUtc.ToUnixTimeMilliseconds()}}}]
            """);
        server.Respond("/fapi/v1/ticker/bookTicker", """
            [{"symbol":"BTCUSDT","bidPrice":"99","askPrice":"100","bidQty":"1","askQty":"1","time":1788782400000}]
            """);
        server.Respond("/fapi/v1/ticker/24hr", """
            [{"symbol":"BTCUSDT","lastPrice":"100","volume":"50","quoteVolume":"5000","openTime":1788696000000,"closeTime":1788782400000}]
            """);
        server.Respond("/fapi/v1/openInterest", """
            {"symbol":"BTCUSDT","openInterest":"3","time":1788782400000}
            """);
        server.Respond("/fapi/v1/fundingInfo", """
            [{"symbol":"BTCUSDT","adjustedFundingRateCap":"0.01","adjustedFundingRateFloor":"-0.01","fundingIntervalHours":8,"disclaimer":false}]
            """);
        server.Respond("/fapi/v1/exchangeInfo", ExchangeInfo(("BTCUSDT", "TRADING", 4133404800000)));
    }

    /// <summary>exchangeInfo with the given symbols: name, status and delivery date in Unix milliseconds.</summary>
    private static string ExchangeInfo(params (string Symbol, string Status, long DeliveryDate)[] symbols) =>
        ExchangeInfo(symbols.Select(item => (item.Symbol, item.Status, item.DeliveryDate, "COIN", "")).ToArray());

    /// <summary>exchangeInfo with the underlying type and sub-type list (JSON items) of each symbol.</summary>
    private static string ExchangeInfo(params (string Symbol, string Status, long DeliveryDate, string Underlying, string SubTypes)[] symbols) =>
        "{\"timezone\":\"UTC\",\"serverTime\":1788782400000,\"rateLimits\":[],\"exchangeFilters\":[],\"assets\":[],\"symbols\":[" +
        string.Join(",", symbols.Select(item =>
            $"{{\"underlyingType\":\"{item.Underlying}\",\"underlyingSubType\":[{item.SubTypes}],\"symbol\":\"{item.Symbol}\",\"pair\":\"{item.Symbol}\",\"contractType\":\"PERPETUAL\",\"deliveryDate\":{item.DeliveryDate},\"onboardDate\":1569398400000,\"status\":\"{item.Status}\",\"baseAsset\":\"BTC\",\"quoteAsset\":\"USDT\",\"marginAsset\":\"USDT\",\"filters\":[],\"orderTypes\":[],\"timeInForce\":[]}}")) +
        "]}";

    private static BinanceExchangeGateway CreateGateway(StubHttpServer server, ILogger<BinanceExchangeGateway>? logger = null,
        BinanceMarketDataCache? cache = null, InstrumentCatalogCache? instruments = null)
    {
        var address = server.BaseAddress.ToString().TrimEnd('/');
        var environment = BinanceEnvironment.CreateCustom(
            "test", address, address, address, address, address,
            address, address, address, address, address);
        var client = new BinanceRestClient(
            null,
            null,
            Options.Create(new BinanceRestOptions
            {
                Environment = environment,
                RateLimiterEnabled = false
            }));

        return new BinanceExchangeGateway(
            client,
            cache ?? new BinanceMarketDataCache(TimeProvider.System, NullLogger<BinanceMarketDataCache>.Instance),
            instruments ?? new InstrumentCatalogCache(TimeProvider.System, NullLogger<InstrumentCatalogCache>.Instance),
            new FakeTimeProvider(GatewayAssertions.ObservedOnUtc),
            logger ?? NullLogger<BinanceExchangeGateway>.Instance);
    }
}
