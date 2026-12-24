using System.Collections.Concurrent;

namespace FundingMonitor.ExchangeIntegration.Gateways;

/// <summary>
/// The last real funding forecast of every Bybit symbol, kept between cycles (the gateways are created
/// per cycle). For about a minute after a payment Bybit reports only the interest part of the rate as
/// fundingRate (0.01% per 8 h, 0.00125% per hour): no premium of the new interval is sampled yet. Within
/// <see cref="Window"/> after the payment such a rate is replaced by the last forecast before it, which is
/// far closer to the coming payment. INITUSDT 24.12: −0.429% before 19:00, 0.00125% until 19:01:01,
/// −0.284% from 19:01:05.
/// </summary>
internal sealed class BybitForecastHold
{
    internal static readonly TimeSpan Window = TimeSpan.FromMinutes(2);
    private const decimal InterestPer8Hours = 0.0001m;

    private readonly ConcurrentDictionary<string, Forecast> _forecasts = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The rate to show and whether it is the last forecast held over the reset after a payment.
    /// Any other rate is remembered as the symbol's last forecast.
    /// </summary>
    public (decimal? Rate, bool Held) Apply(
        string symbol,
        decimal? rate,
        DateTimeOffset? nextFundingTime,
        int? intervalHours,
        DateTimeOffset now)
    {
        if (rate is not { } value || nextFundingTime is not { } next || intervalHours is not (> 0 and int hours))
            return (rate, false);

        if (_forecasts.TryGetValue(symbol, out var last) &&
            next > last.NextFundingTime &&
            now >= last.NextFundingTime && now - last.NextFundingTime < Window &&
            value == InterestPer8Hours * hours / 8 && last.Rate != value)
            return (last.Rate, true);

        _forecasts[symbol] = new Forecast(value, next);
        return (rate, false);
    }

    private readonly record struct Forecast(decimal Rate, DateTimeOffset NextFundingTime);
}
