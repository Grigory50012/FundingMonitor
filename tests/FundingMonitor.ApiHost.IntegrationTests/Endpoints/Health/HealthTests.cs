using System.Net;
using System.Text.Json;
using FundingMonitor.ApiHost.IntegrationTests.Infrastructure;
using Xunit;

namespace FundingMonitor.ApiHost.IntegrationTests.Endpoints.Health;

/// <summary>/health reports the database and the quotes separately, so a failing part is visible at once.</summary>
[Collection(PostgreSqlCollection.Name)]
public sealed class HealthTests(PostgreSqlFixture database) : IntegrationTestBase(database)
{
    [Fact]
    public async Task Health_ReportsEachCheck()
    {
        using var client = Fixture.Factory.CreateClient();

        using var response = await client.GetAsync("/health", TestContext.Current.CancellationToken);

        // No quotes have arrived in the test host, so the service is degraded but still answers 200.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("Degraded", body.RootElement.GetProperty("status").GetString());
        var checks = body.RootElement.GetProperty("checks");
        Assert.Equal("Healthy", checks.GetProperty("history-database").GetProperty("status").GetString());
        Assert.Equal("Degraded", checks.GetProperty("current-quotes").GetProperty("status").GetString());
    }
}
