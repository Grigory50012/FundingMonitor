using Xunit;

namespace FundingMonitor.SharedKernel.UnitTests;

public sealed class AssetTypesTests
{
    [Theory]
    [InlineData(AssetType.Crypto, AssetType.Stock, AssetType.Stock)]
    [InlineData(AssetType.Stock, AssetType.Other, AssetType.Other)]
    [InlineData(AssetType.Commodity, AssetType.Crypto, AssetType.Commodity)]
    [InlineData(AssetType.Stock, AssetType.Stock, AssetType.Stock)]
    public void Combine_MoreSpecificLabelWinsWhicheverLegItIs(AssetType a, AssetType b, AssetType expected)
    {
        Assert.Equal(expected, AssetTypes.Combine(a, b));
        Assert.Equal(expected, AssetTypes.Combine(b, a));
    }

    [Theory]
    [InlineData(null, true, null)]
    [InlineData(" ", true, null)]
    [InlineData("crypto", true, AssetType.Crypto)]
    [InlineData(" Stock ", true, AssetType.Stock)]
    [InlineData("commodity", true, AssetType.Commodity)]
    [InlineData("OTHER", true, AssetType.Other)]
    [InlineData("bonds", false, null)]
    [InlineData("1", false, null)]
    public void TryParse_ReadsApiNames(string? value, bool valid, AssetType? expected)
    {
        Assert.Equal(valid, AssetTypes.TryParse(value, out var type));
        Assert.Equal(expected, type);
    }
}
