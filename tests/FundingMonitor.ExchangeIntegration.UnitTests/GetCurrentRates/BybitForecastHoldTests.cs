using FundingMonitor.ExchangeIntegration.Gateways;
using Xunit;

namespace FundingMonitor.ExchangeIntegration.UnitTests.GetCurrentRates;

public sealed class BybitForecastHoldTests
{
    // INITUSDT 24.12, hourly: −0.429% before the 19:00 payment, then 0.00125% (the interest part
    // alone) until 19:01:01, then the real forecast −0.284%.
    private static readonly DateTimeOffset Payment = new(2026, 12, 24, 16, 0, 0, TimeSpan.Zero);
    private const decimal Interest1h = 0.0000125m;

    [Fact]
    public void InterestRateRightAfterPayment_IsReplacedByLastForecast()
    {
        var hold = new BybitForecastHold();
        hold.Apply("INITUSDT", -0.0042919m, Payment, 1, Payment.AddSeconds(-1));

        Assert.Equal((-0.0042919m, true), hold.Apply("INITUSDT", Interest1h, Payment.AddHours(1), 1, Payment.AddSeconds(8)));
        Assert.Equal((-0.0042919m, true), hold.Apply("INITUSDT", Interest1h, Payment.AddHours(1), 1, Payment.AddSeconds(61)));
        Assert.Equal((-0.00283535m, false), hold.Apply("INITUSDT", -0.00283535m, Payment.AddHours(1), 1, Payment.AddSeconds(65)));
    }

    [Fact]
    public void OldPaymentTimeJustAfterPayment_KeepsTheRateAsItIs()
    {
        var hold = new BybitForecastHold();
        hold.Apply("INITUSDT", -0.0042919m, Payment, 1, Payment.AddSeconds(-1));

        // For a few seconds Bybit still reports the passed payment with its rate.
        Assert.Equal((-0.0042919m, false), hold.Apply("INITUSDT", -0.0042919m, Payment, 1, Payment.AddSeconds(3)));
        Assert.Equal((-0.0042919m, true), hold.Apply("INITUSDT", Interest1h, Payment.AddHours(1), 1, Payment.AddSeconds(8)));
    }

    [Fact]
    public void InterestRateLaterInTheInterval_IsARealForecast()
    {
        var hold = new BybitForecastHold();
        hold.Apply("FIGHTUSDT", 0.0003m, Payment, 4, Payment.AddSeconds(-1));

        Assert.Equal((0.00005m, false), hold.Apply("FIGHTUSDT", 0.00005m, Payment.AddHours(4), 4, Payment + BybitForecastHold.Window));
    }

    [Fact]
    public void UnknownSymbolOrOtherRate_PassesThrough()
    {
        var hold = new BybitForecastHold();
        Assert.Equal((Interest1h, false), hold.Apply("NEWUSDT", Interest1h, Payment.AddHours(1), 1, Payment.AddSeconds(8)));

        hold.Apply("INITUSDT", -0.0042919m, Payment, 1, Payment.AddSeconds(-1));
        Assert.Equal((-0.001m, false), hold.Apply("INITUSDT", -0.001m, Payment.AddHours(1), 1, Payment.AddSeconds(8)));
    }
}
