using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FundingMonitor.ApiHost.IntegrationTests.Infrastructure;
using FundingMonitor.Arbitrage.GetFundingArbitrage;
using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace FundingMonitor.ApiHost.IntegrationTests.Endpoints.Arbitrage;

public sealed class GetArbitrageTests(GetArbitrageTests.Host host) : IClassFixture<GetArbitrageTests.Host>
{
    private static readonly DateTimeOffset FirstPayment = DateTimeOffset.UtcNow.AddHours(1);

    [Theory]
    [InlineData("br")]
    [InlineData("gzip")]
    public async Task CompressesResponses(string encoding)
    {
        using var client = host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/Arbitrage/funding");
        request.Headers.AcceptEncoding.ParseAdd(encoding);

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([encoding], response.Content.Headers.ContentEncoding);
    }

    [Fact]
    public async Task ListsPairedCoins()
    {
        using var client = host.CreateClient();

        var coins = await client.GetFromJsonAsync<string[]>("/api/v1/Arbitrage/coins", TestContext.Current.CancellationToken);

        Assert.NotNull(coins);
        Assert.Equal(["BTC-USDT"], coins);
    }

    [Fact]
    public async Task AppliesFiltersTogether()
    {
        using var client = host.CreateClient();
        var token = TestContext.Current.CancellationToken;
        const string endpoint = "/api/v1/Arbitrage/funding";
        const string filters = "?symbol=BTC&exchanges=Binance,Bybit&minAprPercent=1&sameFundingIntervalOnly=true";
        var all = await client.GetFromJsonAsync<FundingArbitrageDto[]>(endpoint, token);
        Assert.NotNull(all);
        // Binance and OKX both earn 2.19% APR: that pair earns nothing and is hidden.
        Assert.Equal(2, all.Length);
        var filtered = await client.GetFromJsonAsync<FundingArbitrageDto[]>(
            endpoint + filters + "&maxAdversePriceSpreadPercent=2", token);
        Assert.NotNull(filtered);
        var match = Assert.Single(filtered);
        Assert.Equal(-2m, match.PriceSpreadPercent);
        Assert.Equal(99m, match.BidPriceA);
        Assert.Equal(101m, match.AskPriceB);
        Assert.Equal(8, match.FundingIntervalHoursA);
        Assert.Equal(FirstPayment, match.NextFundingTimeA);
        Assert.Equal(FirstPayment.AddHours(1), match.NextFundingTimeB);

        var empty = await client.GetFromJsonAsync<FundingArbitrageDto[]>(
            endpoint + filters + "&maxAdversePriceSpreadPercent=1.99", token);
        Assert.NotNull(empty);
        Assert.Empty(empty);
    }

    [Fact]
    public async Task PairKeepsGivenSidesWhenRatesFavorTheOtherDirection()
    {
        using var client = host.CreateClient();
        var token = TestContext.Current.CancellationToken;

        // The table shorts Binance (2.19% APR) against Bybit (1.095%); a position may hold the opposite.
        var row = await client.GetFromJsonAsync<FundingArbitrageDto>(
            "/api/v1/Arbitrage/funding/pair?symbol=btc-usdt&shortExchange=Bybit&longExchange=Binance&shortSymbol=BTC-USDT", token);

        Assert.NotNull(row);
        Assert.Equal(("Bybit", "Binance"), (row.ShortExchange, row.LongExchange));
        Assert.Equal(-1.095m, row.AprSpread);
        Assert.Equal(2m, row.PriceSpread);
        Assert.Equal((99m, 101m), (row.MarkPriceA, row.MarkPriceB));
    }

    [Fact]
    public async Task PairWithEqualRatesIsShownThoughTheTableHidesIt()
    {
        using var client = host.CreateClient();
        var row = await client.GetFromJsonAsync<FundingArbitrageDto>(
            "/api/v1/Arbitrage/funding/pair?symbol=BTC-USDT&shortExchange=OKX&longExchange=Binance",
            TestContext.Current.CancellationToken);

        Assert.NotNull(row);
        Assert.Equal(0m, row.AprSpread);
        Assert.Equal("OKX", row.ShortExchange);
    }

    [Theory]
    [InlineData("symbol=ETH-USDT&shortExchange=Bybit&longExchange=Binance", HttpStatusCode.NotFound)]
    [InlineData("symbol=BTC-USDT&shortExchange=Bybit&longExchange=Binance&longSymbol=ETH-USDT", HttpStatusCode.NotFound)]
    [InlineData("symbol=BTC-USDT&shortExchange=Bybit&longExchange=Bybit", HttpStatusCode.BadRequest)]
    [InlineData("symbol=BTC-USDT&shortExchange=Unknown&longExchange=Bybit", HttpStatusCode.BadRequest)]
    [InlineData("symbol=BTC&shortExchange=Binance&longExchange=Bybit", HttpStatusCode.BadRequest)]
    public async Task PairRejectsUnknownOrInvalidLegs(string query, HttpStatusCode expected)
    {
        using var client = host.CreateClient();
        using var response = await client.GetAsync("/api/v1/Arbitrage/funding/pair?" + query,
            TestContext.Current.CancellationToken);
        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("minAprPercent=-1")]
    [InlineData("maxAdversePriceSpreadPercent=abc")]
    [InlineData("sameFundingIntervalOnly=abc")]
    [InlineData("minVolume24hUsd=-1")]
    [InlineData("assetType=bonds")]
    public async Task InvalidFilterReturnsBadRequest(string query)
    {
        using var client = host.CreateClient();
        using var response = await client.GetAsync("/api/v1/Arbitrage/funding?" + query,
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("2", "1.095", 1)]
    [InlineData("2.01", "1.095", 0)]
    [InlineData("2", "1.094", 0)]
    public async Task FuturesUsesPriceDirectionAndLimitsAdverseApr(string minSpread, string maxApr, int expected)
    {
        using var client = host.CreateClient();
        var json = await client.GetStringAsync(
            $"/api/v1/Arbitrage/futures?symbol=btc&exchanges=Binance,Bybit&minPriceSpreadPercent={minSpread}&maxAdverseAprPercent={maxApr}",
            TestContext.Current.CancellationToken);
        using var document = JsonDocument.Parse(json);
        Assert.Equal(expected, document.RootElement.GetArrayLength());
        if (expected == 1)
        {
            var pair = document.RootElement[0];
            Assert.Equal("Bybit", pair.GetProperty("shortExchange").GetString());
            Assert.Equal("Binance", pair.GetProperty("longExchange").GetString());
            Assert.Equal(-1.095m, pair.GetProperty("aprSpread").GetDecimal());
        }
    }

    [Theory]
    [InlineData("minPriceSpreadPercent=-1")]
    [InlineData("maxAdverseAprPercent=-1")]
    [InlineData("minVolume24hUsd=-1")]
    [InlineData("exchanges=Unknown")]
    [InlineData("assetType=bonds")]
    public async Task InvalidFuturesFilterReturnsBadRequest(string query)
    {
        using var client = host.CreateClient();
        using var response = await client.GetAsync("/api/v1/Arbitrage/futures?" + query,
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>One host for the class: the quotes are fixed and the endpoints only read them.</summary>
    public sealed class Host : OfflineApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ICurrentMarketDataModule>();
                services.AddSingleton<ICurrentMarketDataModule>(new StubCurrentMarketData());
            });
        }
    }

    private sealed class StubCurrentMarketData : ICurrentMarketDataModule
    {
        public Task<IReadOnlyList<CurrentMarketDataView>> GetCurrentMarketDataAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<CurrentMarketDataView>>(
            [
                Rate("Binance", 99m, 0.00002m, 8),
                Rate("Bybit", 101m, 0.00001m, 8),
                Rate("OKX", 100m, 0.00001m, 4)
            ]);

        private static CurrentMarketDataView Rate(string exchange, decimal price, decimal rate, int interval) =>
            new(ExchangeId.Parse(exchange), Symbol.Create("BTC-USDT"), price, rate, interval,
                exchange == "Bybit" ? FirstPayment.AddHours(1) : FirstPayment, DateTimeOffset.UtcNow,
                rate * 100m * 365m * 24m / interval) { BidPrice = price, AskPrice = price };
    }
}
