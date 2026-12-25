using Xunit;

namespace FundingMonitor.SharedKernel.UnitTests;

public sealed class ExchangeIdTests
{
    [Fact]
    public void Supported_ContainsCanonicalNamesInOrder() =>
        Assert.Equal(["Binance", "Bybit", "OKX"], ExchangeId.Supported.Select(exchange => exchange.Value));

    [Fact]
    public void Parse_IgnoresCaseAndReturnsCanonicalName() =>
        Assert.Equal("Bybit", ExchangeId.Parse("bYbIt").Value);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Kraken")]
    [InlineData(" Bybit ")]
    public void UnknownOrUntrimmedName_IsRejected(string? value)
    {
        Assert.False(ExchangeId.TryParse(value, out _));
        Assert.Throws<ArgumentException>(() => ExchangeId.Parse(value!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void TryParseList_ReturnsNullForMissingFilter(string? value)
    {
        Assert.True(ExchangeId.TryParseList(value, out var exchanges, out var error));
        Assert.Null(exchanges);
        Assert.Null(error);
    }

    [Fact]
    public void TryParseList_TrimsNamesAndPreservesTheirOrderAndDuplicates()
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
    public void TryParseList_ReportsInvalidNameAndSupportedNames(string value, string invalidName)
    {
        Assert.False(ExchangeId.TryParseList(value, out var exchanges, out var error));
        Assert.Null(exchanges);
        Assert.Equal($"Invalid exchange name: '{invalidName}'. Valid values: Binance, Bybit, OKX", error);
    }
}
