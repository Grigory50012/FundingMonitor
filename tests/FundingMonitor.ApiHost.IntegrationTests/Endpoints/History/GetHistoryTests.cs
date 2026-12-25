using System.Net.Http.Json;
using FundingMonitor.ApiHost.IntegrationTests.Infrastructure;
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
        var payments = await client.GetFromJsonAsync<HistoricalFundingRateDto[]>(
            "/api/v1/History?symbol=BTC-USDT&exchanges=Binance&from=2026-11-21T00:00:00Z",
            cancellationToken);
        Assert.NotNull(payments);
        // "from" is inclusive; newest first.
        Assert.Equal([23, 22, 21], payments.Select(payment => payment.FundingTime.Day));
        Assert.All(payments, payment =>
        {
            Assert.Equal("Binance", payment.Exchange);
            Assert.Equal("BTC-USDT", payment.Symbol);
            Assert.Equal(0.0001m, payment.FundingRate);
            Assert.Equal(DateTimeKind.Utc, payment.FundingTime.Kind);
        });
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
