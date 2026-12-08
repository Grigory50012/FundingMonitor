using System.Net;
using System.Net.Http.Json;
using FundingMonitor.HistoricalRates.Persistence;
using FundingMonitor.HistoricalRates.GetHistory;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FundingMonitor.ApiHost.IntegrationTests.Endpoints.History;

[Collection(PostgreSqlCollection.Name)]
public sealed class GetHistoryTests(PostgreSqlFixture database) : IntegrationTestBase(database)
{
    [Fact]
    public async Task GetHistory_FiltersBeforeReturningNewestPayments()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using (var scope = Fixture.Factory.Services.CreateAsyncScope())
        {
            var history = scope.ServiceProvider.GetRequiredService<HistoricalRatesDbContext>();
            history.HistoricalFundingRates.AddRange(
                Payment("Binance", "BTC-USDT", 19),
                Payment("Binance", "BTC-USDT", 20),
                Payment("Binance", "BTC-USDT", 21),
                Payment("Binance", "BTC-USDT", 22),
                Payment("Binance", "BTC-USDT", 23),
                Payment("OKX", "BTC-USDT", 22),
                Payment("Binance", "ETH-USDT", 22));
            await history.SaveChangesAsync(cancellationToken);
        }

        using var client = Fixture.Factory.CreateClient();
        const string query = "/api/v1/History?symbol=BTC-USDT&exchanges=Binance&from=2026-11-20T00:00:00Z&to=2026-11-22T00:00:00Z";
        var payments = await client.GetFromJsonAsync<HistoricalFundingRateDto[]>(query + "&limit=2", cancellationToken);
        Assert.NotNull(payments);
        Assert.Equal([22, 21], payments.Select(payment => payment.FundingTime.Day));
        Assert.All(payments, payment =>
        {
            Assert.Equal("Binance", payment.Exchange);
            Assert.Equal("BTC-USDT", payment.Symbol);
            Assert.Equal(0.0001m, payment.FundingRate);
            Assert.Equal(DateTimeKind.Utc, payment.FundingTime.Kind);
        });

        var inRange = await client.GetFromJsonAsync<HistoricalFundingRateDto[]>(query, cancellationToken);
        Assert.NotNull(inRange);
        Assert.Equal([22, 21, 20], inRange.Select(payment => payment.FundingTime.Day));
    }

    [Theory]
    [InlineData("limit=-1")]
    [InlineData("limit=0")]
    [InlineData("from=2026-11-22T00:00:00Z&to=2026-11-21T00:00:00Z")]
    public async Task GetHistory_InvalidRangeOrLimit_ReturnsBadRequest(string parameters)
    {
        using var client = Fixture.Factory.CreateClient();
        using var response = await client.GetAsync("/api/v1/History?symbol=BTC-USDT&" + parameters,
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("&limit=")]
    [InlineData("&limit=5000")]
    public async Task GetHistory_NeverReturnsMoreThanMaxLimit(string limit)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var start = new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero);
        await using (var scope = Fixture.Factory.Services.CreateAsyncScope())
        {
            var history = scope.ServiceProvider.GetRequiredService<HistoricalRatesDbContext>();
            history.HistoricalFundingRates.AddRange(
                Enumerable.Range(0, 1001).Select(hour => Payment("Bybit", "SOL-USDT", start.AddHours(hour))));
            await history.SaveChangesAsync(cancellationToken);
        }

        using var client = Fixture.Factory.CreateClient();
        var payments = await client.GetFromJsonAsync<HistoricalFundingRateDto[]>(
            "/api/v1/History?symbol=SOL-USDT&exchanges=Bybit" + limit, cancellationToken);

        Assert.NotNull(payments);
        Assert.Equal(1000, payments.Length);
    }

    private static HistoricalFundingRateDb Payment(string exchange, string symbol, int day) =>
        Payment(exchange, symbol, new DateTimeOffset(2026, 11, day, 0, 0, 0, TimeSpan.Zero));

    private static HistoricalFundingRateDb Payment(string exchange, string symbol, DateTimeOffset fundingTime) => new()
    {
        Exchange = exchange,
        NormalizedSymbol = symbol,
        FundingRate = 0.0001m,
        FundingTime = fundingTime,
        CollectedOnUtc = fundingTime
    };
}
