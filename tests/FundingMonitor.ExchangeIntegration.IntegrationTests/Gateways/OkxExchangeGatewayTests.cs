using Microsoft.Extensions.Logging;
using System.Net;
using FundingMonitor.ExchangeIntegration.Gateways;
using Microsoft.Extensions.Options;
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
        Assert.Equal(6, server.Requests.Count);
        // volCcy24h is in coins: 5 BTC at the last price of 100.
        Assert.Equal(500m, rate.Volume24hUsd);
        Assert.Equal(1000m, rate.OpenInterestUsd);
        Assert.Equal(0.01m, rate.FundingRateCap);
        Assert.Equal(-0.01m, rate.FundingRateFloor);
        Assert.Contains("/api/v5/public/funding-rate?instId=ANY", server.Requests);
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
    public async Task CheckHealthAsync_Http200_ReturnsAvailable()
    {
        await using var server = CreateServer();
        server.Respond("/api/v5/public/time", $$"""
            {"code":"0","msg":"","data":[{"ts":"{{GatewayAssertions.ObservedOnUtc.ToUnixTimeMilliseconds()}}"}]}
            """);

        await GatewayAssertions.HealthAvailableAsync(CreateGateway(server), server, "/api/v5/public/time");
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
        var rate = Assert.Single(result.Value!);
        Assert.Equal(0.001m, rate.FundingRate);
        Assert.Null(rate.BidPrice);
        Assert.Null(rate.AskPrice);
        Assert.Null(rate.Volume24hUsd);
        Assert.Equal(1000m, rate.OpenInterestUsd);
        Assert.Single(logger.Levels, level => level == LogLevel.Warning);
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
        server.Respond("/api/v5/market/index-tickers", $$"""
            {"code":"0","msg":"","data":[{"instId":"BTC-USDT","idxPx":"99","high24h":"101","sodUtc0":"99","open24h":"99","low24h":"98","sodUtc8":"99","ts":"{{GatewayAssertions.ObservedOnUtc.ToUnixTimeMilliseconds()}}"}]}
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
            new FixedTimeProvider(GatewayAssertions.ObservedOnUtc),
            logger ?? new TestLogger<OkxExchangeGateway>());
    }
}
