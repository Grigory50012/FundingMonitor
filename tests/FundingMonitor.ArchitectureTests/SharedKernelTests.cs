using FundingMonitor.SharedKernel;
using Xunit;

namespace FundingMonitor.ArchitectureTests;

public sealed class SharedKernelTests
{
    [Theory]
    [InlineData(0.0001, 8, 10.95)]
    [InlineData(-0.0001, 8, -10.95)]
    [InlineData(0.0002, 4, 43.8)]
    [InlineData(0.0001, 1, 87.6)]
    public void FundingApr_AnnualizesPerPaymentRateInPercent(decimal rate, int intervalHours, decimal expected) =>
        Assert.Equal(expected, FundingApr.Calculate(rate, intervalHours));

    [Fact]
    public void ExchangeId_SupportedContainsCanonicalNamesInOrder() =>
        Assert.Equal(["Binance", "Bybit", "OKX"], ExchangeId.Supported.Select(exchange => exchange.Value));

    [Fact]
    public void ExchangeId_TryParseReturnsCanonicalName()
    {
        Assert.True(ExchangeId.TryParse("bYbIt", out var exchange));
        Assert.Equal("Bybit", exchange.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Kraken")]
    [InlineData(" Bybit ")]
    public void ExchangeId_TryParseRejectsUnknownOrUntrimmedName(string? value) =>
        Assert.False(ExchangeId.TryParse(value, out _));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void ExchangeId_ParseListReturnsNullForMissingFilter(string? value)
    {
        Assert.True(ExchangeId.TryParseList(value, out var exchanges, out var error));
        Assert.Null(exchanges);
        Assert.Null(error);
    }

    [Fact]
    public void ExchangeId_ParseListTrimsNamesAndPreservesTheirOrderAndDuplicates()
    {
        Assert.True(ExchangeId.TryParseList(" bybit,, OKX,bybit ", out var exchanges, out _));
        Assert.NotNull(exchanges);
        Assert.Equal(["Bybit", "OKX", "Bybit"], exchanges.Select(exchange => exchange.Value));
        Assert.True(ExchangeId.TryParseList(",,", out var empty, out _));
        Assert.Empty(empty!);
    }

    [Theory]
    [InlineData("Binance, ,OKX", "")]
    [InlineData(" Kraken ", "Kraken")]
    public void ExchangeId_ParseListReportsInvalidNameAndSupportedNames(string value, string invalidName)
    {
        Assert.False(ExchangeId.TryParseList(value, out var exchanges, out var error));
        Assert.Null(exchanges);
        Assert.Equal($"Invalid exchange name: '{invalidName}'. Valid values: Binance, Bybit, OKX", error);
    }

    [Theory]
    [InlineData("Binance", "BTCUSDT", "https://www.binance.com/en/futures/BTCUSDT")]
    [InlineData("Bybit", "BTCUSDT", "https://www.bybit.com/trade/usdt/BTCUSDT")]
    [InlineData("OKX", "BTC-USDT-SWAP", "https://www.okx.com/en/trade-swap/btc-usdt-swap")]
    public void ExchangeCatalog_FormatsFundingSymbolsAndTradeUrls(
        string name, string exchangeSymbol, string tradeUrl)
    {
        var exchange = ExchangeId.Parse(name);
        var symbol = Symbol.Create("BTC-USDT");

        Assert.True(ExchangeCatalog.IsValidSymbol(exchange, exchangeSymbol.ToLowerInvariant()));
        Assert.Equal(symbol, ExchangeCatalog.NormalizeSymbol(exchange, exchangeSymbol.ToLowerInvariant()));
        Assert.Equal(exchangeSymbol, ExchangeCatalog.FormatSymbol(exchange, symbol));
        Assert.Equal(tradeUrl, ExchangeCatalog.GetTradeUrl(exchange, symbol));
    }

    [Theory]
    [InlineData("Binance", "BTCUSDC")]
    [InlineData("Bybit", "BTCUSDC")]
    [InlineData("OKX", "BTC-USDT")]
    public void ExchangeCatalog_RejectsUnexpectedFundingSymbolFormats(string name, string exchangeSymbol)
    {
        var exchange = ExchangeId.Parse(name);

        Assert.False(ExchangeCatalog.IsValidSymbol(exchange, exchangeSymbol));
        Assert.Throws<ArgumentException>(() => ExchangeCatalog.NormalizeSymbol(exchange, exchangeSymbol));
    }

    [Theory]
    [InlineData("Binance")]
    [InlineData("Bybit")]
    [InlineData("OKX")]
    public void ExchangeId_Parse_KnownExchange_RoundTrips(string value)
    {
        var exchange = ExchangeId.Parse(value);
        Assert.Equal(value, exchange.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Kraken")]
    public void ExchangeId_Parse_InvalidExchange_Throws(string value)
    {
        Assert.Throws<ArgumentException>(() => ExchangeId.Parse(value));
    }

    [Theory]
    [InlineData("BTC-USDT")]
    [InlineData("ETH-USDT")]
    public void Symbol_Create_NormalizedSymbol_RoundTrips(string value)
    {
        var symbol = Symbol.Create(value);
        Assert.Equal(value, symbol.Value);
    }

    [Theory]
    [InlineData("Binance", "1000PEPE-USDT", "PEPE-USDT", 1_000)]
    [InlineData("Bybit", "10000SATS-USDT", "SATS-USDT", 10_000)]
    [InlineData("Bybit", "1000000MOG-USDT", "MOG-USDT", 1_000_000)]
    [InlineData("Binance", "1MBABYDOGE-USDT", "BABYDOGE-USDT", 1_000_000)]
    [InlineData("OKX", "PEPE-USDT", "PEPE-USDT", 1)]
    [InlineData("Binance", "1INCH-USDT", "1INCH-USDT", 1)]
    [InlineData("Binance", "1000-USDT", "1000-USDT", 1)]
    [InlineData("Binance", "10000X-USDT", "X-USDT", 10_000)]
    [InlineData("Binance", "1000000-USDT", "1000000-USDT", 1)]
    // Tickers that differ between exchanges.
    [InlineData("Bybit", "SHIB1000-USDT", "SHIB-USDT", 1_000)]
    [InlineData("Bybit", "1000NEIROCTO-USDT", "NEIRO-USDT", 1_000)]
    [InlineData("Bybit", "PUMPFUN-USDT", "PUMP-USDT", 1)]
    [InlineData("Binance", "RAYSOL-USDT", "RAY-USDT", 1)]
    [InlineData("OKX", "QUANT-USDT", "QNT-USDT", 1)]
    [InlineData("Binance", "DATAIP-USDT", "DATA-USDT", 1)]
    [InlineData("Bybit", "NESA-USDT", "NES-USDT", 1)]
    [InlineData("Bybit", "PLAYSOUT-USDT", "PLAY-USDT", 1)]
    [InlineData("OKX", "QNT-USDT", "QNTX-USDT", 1)]
    [InlineData("Binance", "QNT-USDT", "QNT-USDT", 1)]
    // An alias holds only on its exchange.
    [InlineData("Binance", "PUMPFUN-USDT", "PUMPFUN-USDT", 1)]
    // CAT on Binance is Caterpillar; the meme coin keeps its full name.
    [InlineData("Binance", "1000CAT-USDT", "1000CAT-USDT", 1)]
    [InlineData("Bybit", "1000CAT-USDT", "1000CAT-USDT", 1)]
    public void ExchangeCatalog_ResolvesCommonCoin(string exchange, string symbol, string coin, int multiplier)
    {
        Assert.Equal((Symbol.Create(coin), multiplier),
            ExchangeCatalog.ResolveCoin(ExchangeId.Parse(exchange), Symbol.Create(symbol), AssetType.Crypto));
    }

    [Theory]
    // Bybit stocks drop the suffix; the suffix alone, on a coin or on another exchange is left as is.
    [InlineData("Bybit", "AMDSTOCK-USDT", AssetType.Stock, "AMD-USDT", 1)]
    [InlineData("Bybit", "CATSTOCK-USDT", AssetType.Stock, "CAT-USDT", 1)]
    [InlineData("Bybit", "STOCK-USDT", AssetType.Stock, "STOCK-USDT", 1)]
    [InlineData("Bybit", "AMDSTOCK-USDT", AssetType.Crypto, "AMDSTOCK-USDT", 1)]
    [InlineData("Binance", "AMDSTOCK-USDT", AssetType.Stock, "AMDSTOCK-USDT", 1)]
    // Multiplier prefixes are a crypto convention: a TradFi ticker is taken as it is.
    [InlineData("Binance", "1000X-USDT", AssetType.Stock, "1000X-USDT", 1)]
    [InlineData("Binance", "1000X-USDT", AssetType.Crypto, "X-USDT", 1_000)]
    // Aliases hold for any type: OKX names the stock QNT, the others QNTX.
    [InlineData("OKX", "QNT-USDT", AssetType.Stock, "QNTX-USDT", 1)]
    public void ExchangeCatalog_ResolvesByTheExchangeLabel(string exchange, string symbol, AssetType type, string coin, int multiplier)
    {
        Assert.Equal((Symbol.Create(coin), multiplier),
            ExchangeCatalog.ResolveCoin(ExchangeId.Parse(exchange), Symbol.Create(symbol), type));
    }
}
