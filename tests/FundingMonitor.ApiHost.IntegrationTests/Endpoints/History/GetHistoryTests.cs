using System.Net.Http.Json;
using FundingMonitor.HistoricalRates.Infrastructure.Persistence;
using FundingMonitor.HistoricalRates.GetAprStats;
using FundingMonitor.HistoricalRates.GetHistory;
using FundingMonitor.HistoricalRates.Persistence;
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

    [Fact]
    public async Task GetAprStats_BaseAssetAndExchangeFilter_ReturnsCalculatedApr()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var fundingTime = DateTimeOffset.UtcNow.AddMinutes(-5);
        await using (var scope = Fixture.Factory.Services.CreateAsyncScope())
        {
            var history = scope.ServiceProvider.GetRequiredService<HistoricalRatesDbContext>();
            history.HistoricalFundingRates.AddRange(
                Payment("Binance", "BTC-USDT", fundingTime),
                Payment("OKX", "BTC-USDT", fundingTime));
            await history.SaveChangesAsync(cancellationToken);
        }

        using var client = Fixture.Factory.CreateClient();
        var periods = await client.GetFromJsonAsync<AprPeriodStatsDto[]>(
            "/api/v1/History/apr-stats?symbol=BTC&exchanges=Binance", cancellationToken);
        Assert.NotNull(periods);
        var day = Assert.Single(periods, period => period.Days == 1);
        Assert.Equal(3.65m, day.Apr);
        Assert.Equal(1, day.PaymentsCount);
        Assert.All(periods, period => Assert.Equal("Binance", period.Exchange));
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
