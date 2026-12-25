using System.Net;
using FundingMonitor.ApiHost.IntegrationTests.Infrastructure;
using FundingMonitor.CoinIcons.CoinMarketCap;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FundingMonitor.ApiHost.IntegrationTests.Endpoints.CoinIcons;

public sealed class GetCoinIconTests : IDisposable
{
    private readonly TemporaryDirectory _cache = new();
    private readonly OfflineApiFactory _host = new();
    private readonly WebApplicationFactory<Program> _factory;

    public GetCoinIconTests() =>
        _factory = _host.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("CoinIcons:CacheDirectory", _cache.Path);
            builder.ConfigureTestServices(services => services
                .AddHttpClient(CoinMarketCapClient.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => new EmptyCoinMarketCap()));
        });

    public void Dispose()
    {
        _factory.Dispose();
        _host.Dispose();
        _cache.Dispose();
    }

    [Fact]
    public async Task KnownIcon_IsAPngCachedByTheBrowserForADay()
    {
        using var client = _factory.CreateClient();
        // STXX ships with the module, so CoinMarketCap is not asked.
        using var response = await client.GetAsync("/api/v1/Coins/STXX/icon?assetType=stock", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(TimeSpan.FromDays(1), response.Headers.CacheControl?.MaxAge);
        var content = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.Equal([0x89, 0x50, 0x4E, 0x47], content[..4]);
    }

    [Fact]
    public async Task UnknownCoin_IsNotFoundAndNotCached()
    {
        using var client = _factory.CreateClient();
        using var response = await client.GetAsync("/api/v1/Coins/NOPE/icon", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Theory]
    [InlineData("/api/v1/Coins/BTC-USDT/icon")]
    [InlineData("/api/v1/Coins/BTC/icon?assetType=bonds")]
    public async Task InvalidRequest_IsRejected(string url)
    {
        using var client = _factory.CreateClient();
        using var response = await client.GetAsync(url, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private sealed class EmptyCoinMarketCap : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"data":{"cryptoCurrencyMap":[]}}""")
            });
    }
}
