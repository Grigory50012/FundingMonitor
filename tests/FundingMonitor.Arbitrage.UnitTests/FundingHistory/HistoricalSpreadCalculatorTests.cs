using FundingMonitor.Arbitrage.FundingHistory;
using Xunit;

namespace FundingMonitor.Arbitrage.UnitTests.FundingHistory;

public sealed class HistoricalSpreadCalculatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 10, 40, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset LastPayment = new(2026, 12, 6, 8, 0, 0, TimeSpan.Zero);

    private static FundingPoint[] Payments(int intervalHours, int count, Func<int, decimal> rate, DateTimeOffset? last = null) =>
        Enumerable.Range(0, count)
            .Select(index => new FundingPoint((last ?? LastPayment).AddHours(-(count - 1 - index) * intervalHours), rate(count - 1 - index)))
            .ToArray();

    [Fact]
    public void Windows_SumPaymentsOfEachLegAndAnnualize()
    {
        // 8 days of 8h payments: short receives 0.03% per payment, long pays 0.01%.
        var shortLeg = Payments(8, 24, _ => 0.0003m);
        var longLeg = Payments(8, 24, _ => 0.0001m);

        var stats = HistoricalSpreadCalculator.Calculate(shortLeg, longLeg, Now, 8, 8)!;

        // 3 payments a day: (0.03 − 0.01) × 3 × 365 = 21.9% per year in every window.
        Assert.Equal(21.9m, stats.Apr1d);
        Assert.Equal(21.9m, stats.Apr3d);
        Assert.Equal(21.9m, stats.Apr7d);
        Assert.Equal(100m, stats.PositiveShare7d);
        Assert.Equal(7m, stats.HistoryDays);
        Assert.Equal(7m, stats.PositiveStreakDays);
    }

    [Fact]
    public void DifferentIntervals_AreComparedByActualPayments()
    {
        // Short pays every 8h (+0.08%), long every hour (+0.01%): the same 0.24% a day each.
        var shortLeg = Payments(8, 24, _ => 0.0008m);
        var longLeg = Payments(1, 24 * 8, _ => 0.0001m);

        // 40 minutes after the common payment, so both windows hold whole days of payments.
        var stats = HistoricalSpreadCalculator.Calculate(shortLeg, longLeg, LastPayment.AddMinutes(40), 8, 1)!;

        Assert.Equal(0m, stats.Apr1d);
        Assert.Equal(0m, stats.Apr7d);
        Assert.Equal(0m, stats.PositiveShare7d);
    }

    [Fact]
    public void RecentSpike_ShowsInShortWindowsOnly()
    {
        // Spread was negative for a week and turned strongly positive in the last 16 hours.
        var shortLeg = Payments(8, 24, ago => ago < 2 ? 0.01m : 0m);
        var longLeg = Payments(8, 24, _ => 0.0002m);

        var stats = HistoricalSpreadCalculator.Calculate(shortLeg, longLeg, Now, 8, 8)!;

        // 1 day: (2 × 1% − 3 × 0.02%) × 365 = 708.1%; 7 days: (2% − 21 × 0.02%) × 365 / 7 = 82.4%.
        Assert.Equal(708.1m, stats.Apr1d);
        Assert.Equal(82.4m, Math.Round(stats.Apr7d!.Value, 1));
        Assert.True(stats.Apr7d < stats.Apr3d && stats.Apr3d < stats.Apr1d);
        // Positive since the 00:00 payment: 10h40m of 168h.
        Assert.Equal(Math.Round(100m * (10m + 40m / 60m) / 168m, 1), stats.PositiveShare7d);
        Assert.Equal(Math.Round((10m + 40m / 60m) / 24m, 2), stats.PositiveStreakDays);
    }

    [Fact]
    public void EqualRates_WithMillisecondJitter_AreNotPositive()
    {
        // Binance stamps payments a millisecond late now and then; the rates are equal, so no spread.
        var shortLeg = Payments(4, 42, _ => 0.00005m)
            .Select((point, index) => point with { Time = point.Time.AddMilliseconds(index % 3 == 0 ? 1 : 0) })
            .ToArray();
        var longLeg = Payments(4, 42, _ => 0.00005m);

        var stats = HistoricalSpreadCalculator.Calculate(shortLeg, longLeg, Now, 4, 4)!;

        Assert.Equal(0m, stats.PositiveShare7d);
        Assert.Equal(0m, stats.PositiveStreakDays);
    }

    [Fact]
    public void PositiveStreak_IgnoresMillisecondsBetweenLegsPayingAtOnce()
    {
        // FIGHT-USDT on 2026-12-11: Bybit (long) stamped 12:00:00.000, Binance (short) 12:00:00.003.
        // For those 3 ms the new long rate met the old short rate, and the streak restarted.
        var shortLeg = Payments(4, 48, ago => ago == 0 ? 0.0023m : 0.0010m);
        shortLeg[^1] = shortLeg[^1] with { Time = shortLeg[^1].Time.AddMilliseconds(3) };
        var longLeg = Payments(4, 48, ago => ago == 0 ? 0.0013m : 0.0001m);

        var stats = HistoricalSpreadCalculator.Calculate(shortLeg, longLeg, Now, 4, 4)!;

        Assert.Equal(100m, stats.PositiveShare7d);
        Assert.Equal(7m, stats.PositiveStreakDays);
    }

    [Fact]
    public void PositiveStreak_IsZeroWhenSpreadTurnedNegative()
    {
        // Positive all week, the latest short payment went negative.
        var shortLeg = Payments(8, 24, ago => ago == 0 ? -0.001m : 0.0005m);
        var longLeg = Payments(8, 24, _ => 0.0001m);

        var stats = HistoricalSpreadCalculator.Calculate(shortLeg, longLeg, Now, 8, 8)!;

        Assert.Equal(0m, stats.PositiveStreakDays);
        Assert.True(stats.PositiveShare7d > 90m);
    }

    [Fact]
    public void ShortHistory_ReportsCoveredDays()
    {
        // A new listing: 1.5 days of 4h payments on one leg.
        var shortLeg = Payments(4, 9, _ => 0.0005m);
        var longLeg = Payments(4, 24 * 2, _ => 0.0001m);

        var stats = HistoricalSpreadCalculator.Calculate(shortLeg, longLeg, Now, 4, 4)!;

        // 8 gaps × 4h + one interval before the oldest payment + 2h40m since the last payment.
        Assert.Equal(Math.Round((9 * 4 + 2 + 40 / 60m) / 24m, 2), stats.HistoryDays);
        Assert.NotNull(stats.Apr7d);
        // Positive since both legs have payments: from the oldest short payment (32h40m ago).
        Assert.Equal(Math.Round((8 * 4 + 2 + 40 / 60m) / 24m, 2), stats.PositiveStreakDays);
    }

    [Fact]
    public void MissingLeg_ReturnsNoStatistics()
    {
        Assert.Null(HistoricalSpreadCalculator.Calculate(Payments(8, 3, _ => 0.0001m), [], Now, 8, 8));
    }

    [Fact]
    public void Intervals_IgnoreHolesAndFollowIntervalChanges()
    {
        var points = new[]
        {
            new FundingPoint(LastPayment.AddHours(-40), 0m),
            new FundingPoint(LastPayment.AddHours(-36), 0m), // 4h
            new FundingPoint(LastPayment.AddHours(-12), 0m), // 24h hole
            new FundingPoint(LastPayment.AddHours(-11), 0m), // switched to 1h
        };

        Assert.Equal(new decimal?[] { 4m, 4m, 4m, 1m }, HistoricalSpreadCalculator.Intervals(points, 8));
        Assert.Equal(new decimal?[] { 8m }, HistoricalSpreadCalculator.Intervals([points[0]], 8));
    }
}
