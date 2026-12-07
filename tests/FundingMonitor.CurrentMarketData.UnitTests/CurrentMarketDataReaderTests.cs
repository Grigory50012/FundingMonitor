using FundingMonitor.CurrentMarketData.GetCurrentMarketData;
using FundingMonitor.CurrentMarketData.Persistence;
using Xunit;

namespace FundingMonitor.CurrentMarketData.UnitTests;

public sealed class CurrentMarketDataReaderTests
{
    [Fact]
    public void ToView_KnownRateAndInterval_AnnualizesRate()
    {
        var view = CurrentMarketDataReader.ToView(Row(0.0001m, 8));

        Assert.Equal(10.95m, view.Apr);
        Assert.Equal("BTC-USDT", view.Symbol.Value);
        Assert.Equal(99m, view.BidPrice);
    }

    [Theory]
    [InlineData(null, 8)]
    [InlineData(0.0001, null)]
    [InlineData(0.0001, 0)]
    public void ToView_MissingRateOrInterval_ReturnsZeroApr(double? rate, int? intervalHours) =>
        Assert.Equal(0m, CurrentMarketDataReader.ToView(Row((decimal?)rate, intervalHours)).Apr);

    private static CurrentFundingRateDb Row(decimal? fundingRate, int? intervalHours) => new()
    {
        Exchange = "Binance",
        NormalizedSymbol = "BTC-USDT",
        BaseAsset = "BTC",
        QuoteAsset = "USDT",
        MarkPrice = 100m,
        IndexPrice = 100m,
        BidPrice = 99m,
        AskPrice = 101m,
        FundingRate = fundingRate,
        FundingIntervalHours = intervalHours,
        LastSeenOnUtc = new DateTimeOffset(2026, 9, 6, 12, 0, 0, TimeSpan.Zero)
    };
}
