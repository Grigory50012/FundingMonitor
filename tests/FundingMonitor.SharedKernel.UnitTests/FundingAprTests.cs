using Xunit;

namespace FundingMonitor.SharedKernel.UnitTests;

public sealed class FundingAprTests
{
    [Theory]
    [InlineData(0.0001, 8, 10.95)]
    [InlineData(-0.0001, 8, -10.95)]
    [InlineData(0.0002, 4, 43.8)]
    [InlineData(0.0001, 1, 87.6)]
    public void Calculate_AnnualizesPerPaymentRateInPercent(decimal rate, int intervalHours, decimal expected) =>
        Assert.Equal(expected, FundingApr.Calculate(rate, intervalHours));
}
