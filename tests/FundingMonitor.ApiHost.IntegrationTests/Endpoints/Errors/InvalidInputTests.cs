using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace FundingMonitor.ApiHost.IntegrationTests.Endpoints.Errors;

/// <summary>Every invalid query parameter is reported under its own name in one ProblemDetails shape.</summary>
[Collection(PostgreSqlCollection.Name)]
public sealed class InvalidInputTests(PostgreSqlFixture database) : IntegrationTestBase(database)
{
    [Theory]
    [InlineData("/api/v1/History?symbol=BTC", "symbol", "Invalid symbol 'BTC'")]
    [InlineData("/api/v1/History", "symbol", "required")]
    [InlineData("/api/v1/History?symbol=BTC-USDT&exchanges=Kraken", "exchanges", "Invalid exchange name: 'Kraken'")]
    [InlineData("/api/v1/FundingRates?exchanges=Kraken", "exchanges", "Invalid exchange name: 'Kraken'")]
    [InlineData("/api/v1/Arbitrage/funding?exchanges=Kraken", "exchanges", "Invalid exchange name: 'Kraken'")]
    [InlineData("/api/v1/Arbitrage/futures?exchanges=Kraken", "exchanges", "Invalid exchange name: 'Kraken'")]
    [InlineData("/api/v1/Arbitrage/funding?minAprPercent=-1", "minAprPercent", "non-negative")]
    public async Task InvalidParameter_IsReportedUnderItsName(string url, string parameter, string message)
    {
        using var client = Fixture.Factory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        using var response = await client.GetAsync(url, cancellationToken);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(cancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotNull(problem);
        Assert.Equal(400, problem.Status);
        Assert.True(problem.Extensions.ContainsKey("traceId"));
        var error = Assert.Single(Assert.Single(problem.Errors, entry => entry.Key == parameter).Value);
        Assert.Contains(message, error);
    }
}
