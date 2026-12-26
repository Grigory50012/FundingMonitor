using System.Net;
using System.Net.Http.Json;
using FundingMonitor.ApiHost.IntegrationTests.Infrastructure;
using FundingMonitor.Positions;
using Xunit;

namespace FundingMonitor.ApiHost.IntegrationTests.Endpoints.Positions;

[Collection(PostgreSqlCollection.Name)]
public sealed class PositionsTests(PostgreSqlFixture database) : IntegrationTestBase(database)
{
    private const string Endpoint = "/api/v1/Positions";

    private static readonly SavePositionRequest Pepe = new(
        "pepe-usdt", "Binance", "1000PEPE-USDT", "Bybit", "PEPE-USDT",
        ShortQuantity: 1000m, LongQuantity: 1_000_000m, ShortEntryPrice: 0.0112m, LongEntryPrice: 0.0000111m,
        OpenedAtUtc: new DateTimeOffset(2026, 12, 18, 9, 30, 0, TimeSpan.FromHours(3)), Note: " test ");

    [Fact]
    public async Task CreatedPositionIsListedAsOpenUntilClosed()
    {
        var token = TestContext.Current.CancellationToken;
        using var client = Fixture.Factory.CreateClient();

        using var created = await client.PostAsJsonAsync(Endpoint, Pepe, token);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var position = await created.Content.ReadFromJsonAsync<PositionDto>(token);
        Assert.NotNull(position);
        Assert.Equal(("PEPE-USDT", "1000PEPE-USDT", "PEPE-USDT"), (position.Symbol, position.ShortSymbol, position.LongSymbol));
        Assert.Equal(new DateTimeOffset(2026, 12, 18, 6, 30, 0, TimeSpan.Zero), position.OpenedAtUtc);
        Assert.Equal("test", position.Note);
        Assert.Null(position.ClosedAtUtc);

        var open = await client.GetFromJsonAsync<PositionDto[]>(Endpoint, token);
        Assert.Equal(0.0000111m, Assert.Single(open!).LongEntryPrice);

        using var closed = await client.PostAsync($"{Endpoint}/{position.Id}/close", null, token);
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<PositionDto[]>(Endpoint, token))!);
        var history = await client.GetFromJsonAsync<PositionDto[]>(Endpoint + "?status=closed", token);
        Assert.NotNull(Assert.Single(history!).ClosedAtUtc);
    }

    [Fact]
    public async Task UpdateChangesSizesAndKeepsOpeningTimeWhenNotGiven()
    {
        var token = TestContext.Current.CancellationToken;
        using var client = Fixture.Factory.CreateClient();
        using var created = await client.PostAsJsonAsync(Endpoint, Pepe, token);
        var position = (await created.Content.ReadFromJsonAsync<PositionDto>(token))!;

        using var updated = await client.PutAsJsonAsync($"{Endpoint}/{position.Id}",
            Pepe with { ShortQuantity = 1500m, ShortEntryPrice = 0.0113m, OpenedAtUtc = null, Note = null }, token);

        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var stored = await client.GetFromJsonAsync<PositionDto>($"{Endpoint}/{position.Id}", token);
        Assert.Equal((1500m, 0.0113m, position.OpenedAtUtc, (string?)null),
            (stored!.ShortQuantity, stored.ShortEntryPrice, stored.OpenedAtUtc, stored.Note));
    }

    [Fact]
    public async Task DeleteRemovesPositionEnteredByMistake()
    {
        var token = TestContext.Current.CancellationToken;
        using var client = Fixture.Factory.CreateClient();
        using var created = await client.PostAsJsonAsync(Endpoint, Pepe, token);
        var position = (await created.Content.ReadFromJsonAsync<PositionDto>(token))!;

        using var deleted = await client.DeleteAsync($"{Endpoint}/{position.Id}", token);
        using var again = await client.DeleteAsync($"{Endpoint}/{position.Id}", token);
        using var missing = await client.GetAsync($"{Endpoint}/{position.Id}", token);

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("OPTIONS")]
    public async Task OtherSitesAreNotAllowedToUsePositions(string method)
    {
        using var client = Fixture.Factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), Endpoint);
        request.Headers.Add("Origin", "https://other.example");
        if (method == "OPTIONS")
            request.Headers.Add("Access-Control-Request-Method", "DELETE");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.DoesNotContain(response.Headers, header =>
            header.Key.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("localhost:5001", HttpStatusCode.OK)]
    [InlineData("127.0.0.1:5000", HttpStatusCode.OK)]
    [InlineData("other.example:5000", HttpStatusCode.BadRequest)]
    public async Task ApiAnswersOnlyUnderLocalNames(string host, HttpStatusCode expected)
    {
        // A foreign domain pointed at this computer would make its page the same origin as the API.
        using var client = Fixture.Factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, Endpoint);
        request.Headers.Host = host;

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task InvalidPositionIsRejected()
    {
        var token = TestContext.Current.CancellationToken;
        using var client = Fixture.Factory.CreateClient();
        foreach (var request in new[]
                 {
                     Pepe with { LongExchange = "Binance" },
                     Pepe with { ShortExchange = "Kraken" },
                     Pepe with { Symbol = "PEPE" },
                     Pepe with { LongSymbol = "" },
                     Pepe with { ShortQuantity = 0m },
                     Pepe with { LongEntryPrice = -1m },
                     Pepe with { Note = new string('x', 501) },
                     // Does not fit the columns, or would be stored as zero.
                     Pepe with { ShortQuantity = 10_000_000_000_000_000m },
                     Pepe with { LongEntryPrice = 0.0000000000001m },
                     Pepe with { Symbol = new string('A', 60) + "-USDT" },
                     Pepe with { OpenedAtUtc = DateTimeOffset.UtcNow.AddDays(1) }
                 })
        {
            using var response = await client.PostAsJsonAsync(Endpoint, request, token);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        using var status = await client.GetAsync(Endpoint + "?status=all", token);
        Assert.Equal(HttpStatusCode.BadRequest, status.StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<PositionDto[]>(Endpoint, token))!);
    }
}
