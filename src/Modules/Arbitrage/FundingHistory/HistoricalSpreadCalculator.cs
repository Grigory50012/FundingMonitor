using FundingMonitor.SharedKernel;

namespace FundingMonitor.Arbitrage.FundingHistory;

internal readonly record struct FundingPoint(DateTimeOffset Time, decimal Rate);

/// <summary>
/// Spread APR of a Short/Long pair over past windows, how much of the last
/// 7 days the spread was positive and for how many days in a row it has been
/// positive up to now. APR values are percent per year.
/// </summary>
internal sealed record HistoricalSpreadStats(
    decimal? Apr1d,
    decimal? Apr3d,
    decimal? Apr7d,
    decimal? PositiveShare7d,
    decimal HistoryDays,
    decimal? PositiveStreakDays = null);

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

        var segments = Segments(shortPayments, shortIntervals, longPayments, longIntervals, now - MaxDays * Day, now);
        return new HistoricalSpreadStats(
            WindowApr(shortPayments, longPayments, now, 1),
            WindowApr(shortPayments, longPayments, now, 3),
            WindowApr(shortPayments, longPayments, now, MaxDays),
            PositiveShare(segments),
            Math.Min(MaxDays, Math.Round(historyDays, 2)),
            PositiveStreak(segments, now));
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

    // Exchanges stamp payments with millisecond jitter (Binance: 08:00:00.001, 12:00:00.000), which would
    // give 3.9999994h instead of 4h and make equal rates look like a tiny spread.
    private static decimal Hours(TimeSpan span) => Math.Round((decimal)span.TotalHours, 2);

    /// <summary>Days of history behind now: from one interval before the oldest payment.</summary>
    private static decimal Coverage(IReadOnlyList<FundingPoint> payments, decimal?[] intervals, DateTimeOffset now)
    {
        var start = payments[0].Time - TimeSpan.FromHours((double)(intervals[0] ?? 0m));
        return (decimal)(now - start).TotalDays;
    }

    /// <summary>A stretch of time with the same latest settled payments; Spread is null when a leg is unknown.</summary>
    private readonly record struct Segment(DateTimeOffset Start, DateTimeOffset End, decimal? Spread);

    /// <summary>
    /// Splits [from, now] at every payment: in each segment the spread is that of the latest
    /// settled payments of both legs, each annualized with its own interval. Payment times are
    /// compared to the second: Binance may stamp 12:00:00.003 while Bybit stamps 12:00:00.000,
    /// and the 3 ms between them would pair the new rate of one leg with the old rate of the other.
    /// </summary>
    private static List<Segment> Segments(
        IReadOnlyList<FundingPoint> shortPayments,
        decimal?[] shortIntervals,
        IReadOnlyList<FundingPoint> longPayments,
        decimal?[] longIntervals,
        DateTimeOffset from,
        DateTimeOffset now)
    {
        var times = shortPayments.Select(payment => ToSecond(payment.Time))
            .Concat(longPayments.Select(payment => ToSecond(payment.Time)))
            .Where(time => time > from && time <= now)
            .Append(from)
            .Distinct()
            .Order()
            .ToArray();

        var segments = new List<Segment>(times.Length);
        var shortIndex = -1;
        var longIndex = -1;
        for (var index = 0; index < times.Length; index++)
        {
            var time = times[index];
            var end = index + 1 < times.Length ? times[index + 1] : now;
            while (shortIndex + 1 < shortPayments.Count && ToSecond(shortPayments[shortIndex + 1].Time) <= time) shortIndex++;
            while (longIndex + 1 < longPayments.Count && ToSecond(longPayments[longIndex + 1].Time) <= time) longIndex++;
            if (end <= time)
                continue;

            decimal? spread = null;
            if (shortIndex >= 0 && longIndex >= 0 &&
                Annualize(shortPayments[shortIndex].Rate, shortIntervals[shortIndex]) is { } shortApr &&
                Annualize(longPayments[longIndex].Rate, longIntervals[longIndex]) is { } longApr)
                spread = shortApr - longApr;
            segments.Add(new Segment(time, end, spread));
        }

        return segments;
    }

    private static DateTimeOffset ToSecond(DateTimeOffset time) =>
        new(time.Ticks - time.Ticks % TimeSpan.TicksPerSecond, time.Offset);

    /// <summary>Share of the known time when the spread was positive, in percent.</summary>
    private static decimal? PositiveShare(IReadOnlyList<Segment> segments)
    {
        var positive = TimeSpan.Zero;
        var total = TimeSpan.Zero;
        foreach (var segment in segments.Where(segment => segment.Spread is not null))
        {
            total += segment.End - segment.Start;
            if (segment.Spread > 0m)
                positive += segment.End - segment.Start;
        }

        return total > TimeSpan.Zero ? Math.Round(100m * (decimal)(positive / total), 1) : null;
    }

    /// <summary>
    /// Days the spread has stayed positive up to now: since the end of the last non-positive
    /// (or unknown) stretch. 0 when it is not positive now; capped at 7 days.
    /// </summary>
    private static decimal? PositiveStreak(IReadOnlyList<Segment> segments, DateTimeOffset now)
    {
        if (segments.Count == 0 || segments[^1].Spread is null)
            return null;
        var start = segments[0].Start;
        foreach (var segment in segments)
        {
            if (segment.Spread is not > 0m)
                start = segment.End;
        }

        return Math.Min(MaxDays, Math.Round((decimal)(now - start).TotalDays, 2));
    }

    private static decimal? Annualize(decimal rate, decimal? intervalHours) =>
        intervalHours is > 0m ? FundingApr.Calculate(rate, intervalHours.Value) : null;
}
