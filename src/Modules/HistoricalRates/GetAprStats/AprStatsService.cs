using FundingMonitor.HistoricalRates.Infrastructure.Persistence;
using FundingMonitor.HistoricalRates.Persistence;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace FundingMonitor.HistoricalRates.GetAprStats;

public sealed class AprStatsService(
    IHistoricalRatesRepository repository,
    IMemoryCache cache,
    IOptions<AprStatsOptions> options,
    TimeProvider timeProvider,
    AprStatsCacheInvalidation cacheInvalidation)
{
    private static readonly IReadOnlyCollection<int> DefaultPeriods = [1, 2, 3, 7, 14, 21, 30];

    private static readonly Dictionary<int, string> PeriodLabels = new()
    {
        [1] = "1 день", [2] = "2 дня", [3] = "3 дня", [7] = "7 дней",
        [14] = "14 дней", [21] = "21 день", [30] = "30 дней"
    };

    public async Task<IReadOnlyList<AprPeriodStats>> GetAprStatsAsync(
        Symbol symbol,
        IReadOnlyCollection<ExchangeId>? exchanges,
        CancellationToken cancellationToken)
    {
        var cacheKey = $"apr:{symbol.Value}:{(exchanges is null ? "all" : string.Join(',', exchanges.OrderBy(item => item.Value).Select(item => item.Value)))}";
        return await cache.GetOrCreateAsync(cacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(options.Value.CacheDurationMinutes);
            entry.Size = 1;
            entry.AddExpirationToken(cacheInvalidation.GetToken(symbol));
            var history = await repository.GetHistoryAsync(
                new HistoricalRatesQuery(
                    symbol,
                    exchanges,
                    timeProvider.GetUtcNow().AddDays(-options.Value.MaxHistoryDays),
                    null,
                    10000),
                cancellationToken);
            return Calculate(history, options.Value.Periods ?? DefaultPeriods);
        }) ?? [];
    }

    private static IReadOnlyList<AprPeriodStats> Calculate(
        IReadOnlyList<HistoricalFundingRate> history,
        IReadOnlyCollection<int> periods)
    {
        var result = new List<AprPeriodStats>();
        foreach (var group in history.GroupBy(item => item.Exchange))
        {
            var rates = group.OrderByDescending(item => item.FundingTime).ToArray();
            var uniqueDates = rates.Select(item => item.FundingTime.UtcDateTime.Date)
                .Distinct().OrderByDescending(item => item).ToArray();
            foreach (var days in periods)
            {
                var dates = uniqueDates.Take(days).ToHashSet();
                var selected = rates.Where(item => dates.Contains(item.FundingTime.UtcDateTime.Date)).ToArray();
                if (selected.Length == 0)
                    continue;
                var total = selected.Sum(item => item.FundingRate);
                var average = total / selected.Length;
                result.Add(new AprPeriodStats(
                    group.Key,
                    PeriodLabels.GetValueOrDefault(days, $"{days} дней"),
                    days,
                    total * 100m * (365m / days),
                    total * 100m,
                    selected.Length,
                    average * 100m));
            }
        }
        return result;
    }
}
