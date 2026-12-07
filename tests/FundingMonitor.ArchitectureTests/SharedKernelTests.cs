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
    public void ExchangeId_ParseListReturnsNullForMissingFilter(string? value) =>
        Assert.Null(ExchangeId.ParseList(value));

    [Fact]
    public void ExchangeId_ParseListTrimsNamesAndPreservesTheirOrderAndDuplicates()
    {
        var exchanges = ExchangeId.ParseList(" bybit,, OKX,bybit ");
        Assert.NotNull(exchanges);
        Assert.Equal(["Bybit", "OKX", "Bybit"], exchanges.Select(exchange => exchange.Value));
        Assert.Empty(ExchangeId.ParseList(",,")!);
    }

    [Theory]
    [InlineData("Binance, ,OKX", "")]
    [InlineData(" Kraken ", "Kraken")]
    public void ExchangeId_ParseListReportsInvalidNameAndSupportedNames(string value, string invalidName)
    {
        var exception = Assert.Throws<ArgumentException>(() => ExchangeId.ParseList(value));
        Assert.Equal($"Invalid exchange name: '{invalidName}'. Valid values: Binance, Bybit, OKX",
            exception.Message);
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
}
