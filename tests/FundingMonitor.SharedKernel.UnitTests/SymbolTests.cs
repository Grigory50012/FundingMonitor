using Xunit;

namespace FundingMonitor.SharedKernel.UnitTests;

public sealed class SymbolTests
{
    [Theory]
    [InlineData("BTC-USDT")]
    [InlineData(" btc-usdt ")]
    public void Create_TrimsAndUppercases(string value) =>
        Assert.Equal("BTC-USDT", Symbol.Create(value).Value);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("BTCUSDT")]
    [InlineData("-B")]
    [InlineData("-USDT")]
    [InlineData("BTC-")]
    [InlineData("---")]
    public void ValueThatIsNotAPair_IsRejected(string? value)
    {
        Assert.False(Symbol.TryCreate(value, out _));
        Assert.Throws<ArgumentException>(() => Symbol.Create(value!));
    }
}
