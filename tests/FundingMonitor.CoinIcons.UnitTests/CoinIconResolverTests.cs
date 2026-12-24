using System.Text.Json;
using FundingMonitor.CoinIcons;
using FundingMonitor.CoinIcons.CoinMarketCap;
using FundingMonitor.SharedKernel;
using Xunit;

namespace FundingMonitor.CoinIcons.UnitTests;

public sealed class CoinIconResolverTests
{
    // Real entries of the CoinMarketCap map, 2026-12-24.
    private static readonly CoinIconResolver Resolver = new(
    [
        new CoinMarketCapListing(30701, "XAU", "XAU9999 Meme", 6817),
        new CoinMarketCapListing(41120, "XAU", "Gold (Derivatives)", 6966),
        new CoinMarketCapListing(9903, "CVX", "Convex Finance", 158),
        new CoinMarketCapListing(42001, "CVX", "Chevron Corporation (Derivatives)", 7330),
        new CoinMarketCapListing(32000, "BTR", "Bitrue Coin", 1269),
        new CoinMarketCapListing(36000, "BTR", "Bitlayer", 653),
        new CoinMarketCapListing(37671, "OPENAI", "OpenAI tokenized stock (PreStocks)", 1367),
        new CoinMarketCapListing(39485, "OPENAI", "OpenAI (Derivatives)", 6995),
        new CoinMarketCapListing(24478, "PEPE", "Pepe", 30),
        new CoinMarketCapListing(50000, "NEW", "Unranked", null),
        new CoinMarketCapListing(50001, "NEW", "Ranked", 4000),
        new CoinMarketCapListing(42699, "PFE", "Pfizer Inc (Derivative)", 7389),
        new CoinMarketCapListing(37063, "PFEX", "Pfizer tokenized stock (xStock)", 2312),
        new CoinMarketCapListing(15798, "MPWR", "Empower", 5798),
        new CoinMarketCapListing(42811, "MPWRX", "Monolithic Power Systems Inc tokenized stock (xStock)", 3161),
        new CoinMarketCapListing(40702, "RBLX", "Roblox Tokenized Stock (Robinhood)", 2048),
        new CoinMarketCapListing(2689, "RBLX", "Rublix", 3480),
        new CoinMarketCapListing(40236, "CGNX", "Cognex Corp (Derivatives)", null, Untracked: true),
        new CoinMarketCapListing(9442, "CROSS", "CrossPad", null, Untracked: true),
        new CoinMarketCapListing(36720, "FLY", "Fly.trade", 3549),
        new CoinMarketCapListing(42664, "FLYc", "Firefly Aerospace Inc. Tokenized Stock (Coinbase)", null, Untracked: true)
    ]);

    [Theory]
    [InlineData("BTR", 36000)]       // best rank among assets with one ticker
    [InlineData("CVX", 9903)]        // the coin, not the Chevron perpetual
    [InlineData("XAU", 30701)]       // a crypto pair named XAU is the coin
    [InlineData("1000PEPE", 24478)]  // exchange multiplier prefix
    [InlineData("NEW", 50001)]       // unranked entries last
    public void Crypto_TakesBestRankedCoin(string coin, int expected)
    {
        Assert.Equal(expected, Resolver.Resolve(coin, AssetType.Crypto));
    }

    [Theory]
    [InlineData("XAU", AssetType.Commodity, 41120)]
    [InlineData("CVX", AssetType.Stock, 42001)]
    [InlineData("OPENAI", AssetType.Other, 39485)]
    public void TradFi_TakesOnlyDerivativesEntry(string coin, AssetType type, int expected)
    {
        Assert.Equal(expected, Resolver.Resolve(coin, type));
    }

    [Fact]
    public void CryptoUnderAnotherTicker_TakesItsManualMatch()
    {
        // CoinMarketCap lists Pharos as PROS; the exchanges call the contract PHAROS.
        Assert.Equal(39682, Resolver.Resolve("PHAROS", AssetType.Crypto));
    }

    [Fact]
    public void KoreanStock_TakesItsExchangeCodeEntry()
    {
        // CoinMarketCap lists Samsung Electronics as 005930; the exchanges call the contract SAMSUNG.
        Assert.Equal(39503, Resolver.Resolve("SAMSUNG", AssetType.Stock));
    }

    [Fact]
    public void TradFi_ReadsSingularDerivativeEntry()
    {
        // CoinMarketCap names some perpetuals "(Derivative)": PFE, MELI, EWZS.
        Assert.Equal(42699, Resolver.Resolve("PFE", AssetType.Stock));
    }

    [Fact]
    public void TradFi_WithoutDerivative_TakesTokenizedStock()
    {
        // xStock MPWRX, not the coin Empower under MPWR.
        Assert.Equal(42811, Resolver.Resolve("MPWR", AssetType.Stock));
    }

    [Fact]
    public void TradFi_IgnoresRobinhoodTokens()
    {
        // Robinhood tokens carry Robinhood's logo, and the coin Rublix under RBLX is not Roblox.
        Assert.Null(Resolver.Resolve("RBLX", AssetType.Stock));
    }

    [Fact]
    public void Crypto_IgnoresTokenizedStockUnderItsTicker()
    {
        Assert.Equal(2689, Resolver.Resolve("RBLX", AssetType.Crypto));
    }

    [Fact]
    public void TradFi_TakesUntrackedDerivative()
    {
        Assert.Equal(40236, Resolver.Resolve("CGNX", AssetType.Stock));
    }

    [Fact]
    public void Crypto_IgnoresUntrackedNamesake()
    {
        // CROSS takes its manual match (ONEchain), never the dead CrossPad under its ticker.
        Assert.Equal(37166, Resolver.Resolve("CROSS", AssetType.Crypto));
    }

    [Fact]
    public void TradFi_IgnoresCoinbaseTokenAndNamesakeCoin()
    {
        // Firefly Aerospace: CoinMarketCap draws its Coinbase token FLYc as Fly Leasing, and Fly.trade is a coin.
        Assert.Null(Resolver.Resolve("FLY", AssetType.Stock));
    }

    [Fact]
    public void TradFi_WithoutDerivativesEntry_HasNoIcon()
    {
        // A stock ticker must not take the icon of a coin that shares it.
        Assert.Null(Resolver.Resolve("PEPE", AssetType.Stock));
    }

    [Fact]
    public void Crypto_IgnoresTokenizedStocksAndDerivatives()
    {
        Assert.Null(Resolver.Resolve("OPENAI", AssetType.Crypto));
    }

    [Fact]
    public void UnknownCoin_HasNoIcon()
    {
        Assert.Null(Resolver.Resolve("NOPE", AssetType.Crypto));
    }

    [Fact]
    public void ReadPage_ReadsCryptoCurrencyMap()
    {
        using var document = JsonDocument.Parse("""
            {"data":{"exchangeMap":[{"id":16,"name":"Poloniex"}],"cryptoCurrencyMap":[
              {"id":1,"name":"Bitcoin","symbol":"BTC","slug":"bitcoin","rank":1,"is_active":1},
              {"id":7,"name":"No rank","symbol":"NR"},
              {"id":8,"name":"No symbol"}
            ]},"status":{"error_code":"0"}}
            """);

        var page = CoinMarketCapClient.ReadPage(document.RootElement);

        Assert.Equal([new CoinMarketCapListing(1, "BTC", "Bitcoin", 1), new CoinMarketCapListing(7, "NR", "No rank", null)], page);
    }

    [Fact]
    public void ReadPage_ErrorResponse_Throws()
    {
        using var document = JsonDocument.Parse("""
            {"status":{"error_code":"400","error_message":"\"limit\" must be greater than 1 and less than 10,000"}}
            """);

        var error = Assert.Throws<InvalidDataException>(() => CoinMarketCapClient.ReadPage(document.RootElement));
        Assert.Contains("limit", error.Message);
    }
}
