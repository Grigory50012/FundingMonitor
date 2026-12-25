using System.Net;
using System.Net.Http.Json;
using FundingMonitor.ApiHost.IntegrationTests.Infrastructure;
using FundingMonitor.CurrentMarketData.GetOrderBook;
using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace FundingMonitor.ApiHost.IntegrationTests.Endpoints.OrderBook;

[Collection(PostgreSqlCollection.Name)]
public sealed class GetOrderBookTests(PostgreSqlFixture database) : IntegrationTestBase(database)
{
    [Fact]
    public async Task GetOrderBook_ReturnsLevelsFromTheExchange()
    {
        using var client = CreateClient(Result<OrderBookSnapshot>.Success(new OrderBookSnapshot(
            ExchangeId.Parse("Bybit"), Symbol.Create("FIGHT-USDT"),
            [new OrderBookLevel(0.0369m, 320m)], [new OrderBookLevel(0.037m, 4640m)], DateTimeOffset.UnixEpoch)));

        var book = await client.GetFromJsonAsync<OrderBookDto>(
            "/api/v1/OrderBook?exchange=bybit&symbol=FIGHT-USDT", TestContext.Current.CancellationToken);

        Assert.NotNull(book);
        Assert.Equal("Bybit", book.Exchange);
        Assert.Equal(new OrderBookLevelDto(0.0369m, 320m), Assert.Single(book.Bids));
        Assert.Equal(new OrderBookLevelDto(0.037m, 4640m), Assert.Single(book.Asks));
    }

    [Theory]
    [InlineData("/api/v1/OrderBook?exchange=Kraken&symbol=FIGHT-USDT", HttpStatusCode.BadRequest)]
    [InlineData("/api/v1/OrderBook?exchange=Bybit&symbol=FIGHT", HttpStatusCode.BadRequest)]
    [InlineData("/api/v1/OrderBook?exchange=Bybit&symbol=NOPE-USDT", HttpStatusCode.BadGateway)]
    public async Task GetOrderBook_InvalidRequestOrExchangeFailure_ReturnsProblem(string url, HttpStatusCode expected)
    {
        using var client = CreateClient(Result<OrderBookSnapshot>.Failure(new Error("Exchange.InvalidRequest", "Unknown symbol")));

        var response = await client.GetAsync(url, TestContext.Current.CancellationToken);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task GetOrderBook_ExchangeTimeout_ReturnsBadGatewayWithTheCode()
    {
        using var client = CreateClient(Result<OrderBookSnapshot>.Failure(new Error("Exchange.Timeout", "Too slow")));

        var response = await client.GetAsync("/api/v1/OrderBook?exchange=Bybit&symbol=FIGHT-USDT", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Contains("Exchange.Timeout", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    private HttpClient CreateClient(Result<OrderBookSnapshot> result) =>
        Fixture.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IExchangeOrderBookModule>();
            services.AddSingleton<IExchangeOrderBookModule>(new StubModule(result));
        })).CreateClient();

    private sealed class StubModule(Result<OrderBookSnapshot> result) : IExchangeOrderBookModule
    {
        public Task<Result<OrderBookSnapshot>> GetOrderBookAsync(
            ExchangeId exchange, Symbol symbol, CancellationToken cancellationToken) => Task.FromResult(result);
    }
}
