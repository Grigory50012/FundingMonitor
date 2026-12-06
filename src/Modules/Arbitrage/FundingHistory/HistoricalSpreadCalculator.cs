namespace FundingMonitor.Arbitrage.FundingHistory;

internal readonly record struct FundingPoint(DateTimeOffset Time, decimal Rate);

/// <summary>
/// Spread APR of a Short/Long pair over past windows and how much of the last
/// 7 days the spread was positive. APR values are percent per year.
/// </summary>
internal sealed record HistoricalSpreadStats(
    decimal? Apr1d,
    decimal? Apr3d,
    decimal? Apr7d,
    decimal? PositiveShare7d,
    decimal HistoryDays);

internal static class HistoricalSpreadCalculator
{
    internal const int MaxDays = 7;
    private const decimal MaxIntervalHours = 8.5m;
    private static readonly TimeSpan Day = TimeSpan.FromDays(1);

    /// <param name="shortPayments">Payments of the short leg, oldest first.</param>
    /// <param name="longPayments">Payments of the long leg, oldest first.</param>
    /// <param name="shortIntervalHours">Current interval of the short leg, used when history cannot tell.</param>
    /// <param name="longIntervalHours">Current interval of the long leg, used when history cannot tell.</param>
    public static HistoricalSpreadStats? Calculate(
        IReadOnlyList<FundingPoint> shortPayments,
        IReadOnlyList<FundingPoint> longPayments,
        DateTimeOffset now,
        int? shortIntervalHours,
        int? longIntervalHours)
    {
        if (shortPayments.Count == 0 || longPayments.Count == 0)
            return null;

        var shortIntervals = Intervals(shortPayments, shortIntervalHours);
        var longIntervals = Intervals(longPayments, longIntervalHours);
        var historyDays = Math.Min(
            Coverage(shortPayments, shortIntervals, now),
            Coverage(longPayments, longIntervals, now));

        return new HistoricalSpreadStats(
            WindowApr(shortPayments, longPayments, now, 1),
            WindowApr(shortPayments, longPayments, now, 3),
            WindowApr(shortPayments, longPayments, now, MaxDays),
            PositiveShare(shortPayments, shortIntervals, longPayments, longIntervals, now - MaxDays * Day, now),
            Math.Min(MaxDays, Math.Round(historyDays, 2)));
    }

    /// <summary>(Σshort − Σlong) over (now − days, now], annualized; null when a leg has no payment there.</summary>
    private static decimal? WindowApr(
        IReadOnlyList<FundingPoint> shortPayments,
        IReadOnlyList<FundingPoint> longPayments,
        DateTimeOffset now,
        int days)
    {
        var start = now - days * Day;
        var shortSum = Sum(shortPayments, start, now, out var shortCount);
        var longSum = Sum(longPayments, start, now, out var longCount);
        if (shortCount == 0 || longCount == 0)
            return null;
        return (shortSum - longSum) * 100m * 365m / days;
    }

    private static decimal Sum(IReadOnlyList<FundingPoint> payments, DateTimeOffset start, DateTimeOffset end, out int count)
    {
        var sum = 0m;
        count = 0;
        foreach (var payment in payments)
        {
            if (payment.Time <= start || payment.Time > end)
                continue;
            sum += payment.Rate;
            count++;
        }
        return sum;
    }

    /// <summary>
    /// Interval of every payment: the gap to the previous one (the first uses the gap to the next).
    /// Gaps over 8.5h are holes in the history, so the neighbouring interval or the current one is used.
    /// </summary>
    internal static decimal?[] Intervals(IReadOnlyList<FundingPoint> payments, int? fallbackHours)
    {
        var result = new decimal?[payments.Count];
        for (var index = 0; index < payments.Count; index++)
        {
            var gap = index > 0
                ? Hours(payments[index].Time - payments[index - 1].Time)
                : payments.Count > 1 ? Hours(payments[1].Time - payments[0].Time) : (decimal?)null;
            var valid = gap is > 0m and <= MaxIntervalHours ? gap : null;
            result[index] = valid ?? (index > 0 ? result[index - 1] : null) ?? (fallbackHours is > 0 ? fallbackHours : null);
        }
        return result;
    }

    private static decimal Hours(TimeSpan span) => (decimal)span.TotalHours;

    /// <summary>Days of history behind now: from one interval before the oldest payment.</summary>
    private static decimal Coverage(IReadOnlyList<FundingPoint> payments, decimal?[] intervals, DateTimeOffset now)
    {
        var start = payments[0].Time - TimeSpan.FromHours((double)(intervals[0] ?? 0m));
        return (decimal)(now - start).TotalDays;
    }

    /// <summary>
    /// Share of time in [from, now] when the spread of the latest settled payments
    /// (each annualized with its own interval) was positive, in percent.
    /// </summary>
    private static decimal? PositiveShare(
        IReadOnlyList<FundingPoint> shortPayments,
        decimal?[] shortIntervals,
        IReadOnlyList<FundingPoint> longPayments,
        decimal?[] longIntervals,
        DateTimeOffset from,
        DateTimeOffset now)
    {
        var times = shortPayments.Select(payment => payment.Time)
            .Concat(longPayments.Select(payment => payment.Time))
            .Where(time => time > from && time <= now)
            .Append(from)
            .Distinct()
            .Order()
            .ToArray();

        var shortIndex = -1;
        var longIndex = -1;
        var positive = TimeSpan.Zero;
        var total = TimeSpan.Zero;
        for (var index = 0; index < times.Length; index++)
        {
            var time = times[index];
            var end = index + 1 < times.Length ? times[index + 1] : now;
            while (shortIndex + 1 < shortPayments.Count && shortPayments[shortIndex + 1].Time <= time) shortIndex++;
            while (longIndex + 1 < longPayments.Count && longPayments[longIndex + 1].Time <= time) longIndex++;
            if (shortIndex < 0 || longIndex < 0 || end <= time)
                continue;

            var shortApr = Annualize(shortPayments[shortIndex].Rate, shortIntervals[shortIndex]);
            var longApr = Annualize(longPayments[longIndex].Rate, longIntervals[longIndex]);
            if (shortApr is null || longApr is null)
                continue;

            total += end - time;
            if (shortApr.Value - longApr.Value > 0m)
                positive += end - time;
        }

        return total > TimeSpan.Zero ? Math.Round(100m * (decimal)(positive / total), 1) : null;
    }

    private static decimal? Annualize(decimal rate, decimal? intervalHours) =>
        intervalHours is > 0m ? rate * 100m * 24m / intervalHours.Value * 365m : null;
}
