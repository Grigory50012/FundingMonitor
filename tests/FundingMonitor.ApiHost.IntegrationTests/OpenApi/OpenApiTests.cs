using System.Net;
using System.Text.Json;
using FundingMonitor.ApiHost.IntegrationTests.Infrastructure;
using Xunit;

namespace FundingMonitor.ApiHost.IntegrationTests.OpenApi;

/// <summary>The document the frontend types are generated from.</summary>
public sealed class OpenApiTests(OfflineApiFactory factory) : IClassFixture<OfflineApiFactory>
{
    [Fact]
    public async Task Document_ListsEveryEndpoint()
    {
        using var document = await ReadDocumentAsync();
        var operations = document.RootElement.GetProperty("paths").EnumerateObject()
            .SelectMany(path => path.Value.EnumerateObject().Select(operation => $"{operation.Name} {path.Name}"));

        Assert.Equal(
            new[]
            {
                "get /api/v1/Arbitrage/coins",
                "get /api/v1/Arbitrage/funding",
                "get /api/v1/Arbitrage/funding/pair",
                "get /api/v1/Arbitrage/futures",
                "get /api/v1/Coins/{coin}/icon",
                "get /api/v1/History",
                "get /api/v1/OrderBook",
                "get /api/v1/Positions",
                "post /api/v1/Positions",
                "delete /api/v1/Positions/{id}",
                "get /api/v1/Positions/{id}",
                "put /api/v1/Positions/{id}",
                "post /api/v1/Positions/{id}/close"
            }.Order(StringComparer.Ordinal),
            operations.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("/api/v1/Arbitrage/funding",
        "assetType,exchanges,maxAdversePriceSpreadPercent,minAprPercent,minVolume24hUsd,sameFundingIntervalOnly,symbol")]
    [InlineData("/api/v1/Arbitrage/futures",
        "assetType,exchanges,maxAdverseAprPercent,minPriceSpreadPercent,minVolume24hUsd,symbol")]
    [InlineData("/api/v1/History", "exchanges,from,symbol")]
    public async Task Document_ListsFilterParameters(string path, string expected)
    {
        using var document = await ReadDocumentAsync();
        var parameters = document.RootElement.GetProperty("paths").GetProperty(path)
            .GetProperty("get").GetProperty("parameters").EnumerateArray()
            .Select(parameter => parameter.GetProperty("name").GetString())
            .Order(StringComparer.Ordinal);

        Assert.Equal(expected, string.Join(',', parameters));
    }

    [Fact]
    public async Task Document_DescribesNumbersAsNumbers()
    {
        // Without strict number handling the generated frontend types become "number | string".
        using var document = await ReadDocumentAsync();
        var properties = document.RootElement.GetProperty("components").GetProperty("schemas")
            .GetProperty("FundingArbitrageDto").GetProperty("properties");

        foreach (var property in new[] { "bidPriceA", "fundingRateA", "aprA", "aprSpread" })
            Assert.Equal("number", properties.GetProperty(property).GetProperty("type").GetString());
    }

    [Fact]
    public async Task Document_IsSavedForFrontendTypeCheck()
    {
        // CI generates the frontend types from this file, next to the test assembly, and compares them with the
        // committed ones (.github/workflows/ci.yml): this needs neither a running API nor a database.
        using var document = await ReadDocumentAsync();
        await File.WriteAllTextAsync(Path.Combine(AppContext.BaseDirectory, "openapi.json"),
            document.RootElement.GetRawText(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Scalar_IsServedInDevelopment()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/scalar", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<JsonDocument> ReadDocumentAsync()
    {
        using var client = factory.CreateClient();
        return JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken));
    }
}
