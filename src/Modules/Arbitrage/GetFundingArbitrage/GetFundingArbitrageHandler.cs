using FundingMonitor.Arbitrage.FundingHistory;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.Arbitrage.GetFundingArbitrage;

public sealed class GetFundingArbitrageHandler
{
    private readonly FundingArbitrageDetector _detector;
    private readonly FundingHistoryCache? _history;
    private readonly TimeProvider _timeProvider;

    internal GetFundingArbitrageHandler(
        FundingArbitrageDetector detector,
        FundingHistoryCache? history = null,
        TimeProvider? timeProvider = null)
    {
        _detector = detector;
        _history = history;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    internal async Task<IReadOnlyList<FundingArbitrageDto>> HandleAsync(
        GetFundingArbitrageQuery query,
        CancellationToken cancellationToken)
    {
        var opportunities = await _detector.DetectAsync(cancellationToken);
        var filtered = ApplyFilters(opportunities, query).ToList();
        var history = _history is null ? null : await _history.GetAsync(cancellationToken);
        var now = _timeProvider.GetUtcNow();
        return filtered.Select(opportunity => ToDto(opportunity, Stats(opportunity, history, now))).ToList().AsReadOnly();
    }

    private static IEnumerable<FundingArbitrageOpportunity> ApplyFilters(
        IReadOnlyList<FundingArbitrageOpportunity> opportunities,
        GetFundingArbitrageQuery query)
    {
        IEnumerable<FundingArbitrageOpportunity> filtered = opportunities;

        filtered = filtered.Where(opportunity =>
            ArbitragePair.Matches(opportunity.Symbol, opportunity.ExchangeA, opportunity.ExchangeB,
                query.Symbol, query.Exchanges));

        // Equal rates earn nothing: such pairs are never an entry, whatever the other filters.
        filtered = filtered.Where(opportunity => opportunity.AprSpread is not 0m);

        if (query.MinAprPercent is { } minAprPercent)
            filtered = filtered.Where(opportunity => opportunity.AprSpread >= minAprPercent);

        if (query.MaxAdversePriceSpreadPercent is { } maxAdverseSpreadPercent)
            filtered = filtered.Where(opportunity => opportunity.PriceSpreadPercent >= -maxAdverseSpreadPercent);

        if (query.MinVolume24hUsd is not null)
            filtered = filtered.Where(opportunity =>
                ArbitragePair.HasVolume(opportunity.Volume24hUsdA, opportunity.Volume24hUsdB, query.MinVolume24hUsd));

        if (query.SameFundingIntervalOnly)
            filtered = filtered.Where(opportunity =>
                opportunity.FundingIntervalHoursA is > 0 &&
                opportunity.FundingIntervalHoursA == opportunity.FundingIntervalHoursB);

        return filtered.OrderByDescending(opportunity => opportunity.AprSpread);
    }

    private static HistoricalSpreadStats? Stats(
        FundingArbitrageOpportunity opportunity,
        IReadOnlyDictionary<(ExchangeId, Symbol), FundingPoint[]>? history,
        DateTimeOffset now)
    {
        if (history is null || opportunity.ShortExchange is not { } shortExchange || opportunity.LongExchange is not { } longExchange)
            return null;
        if (!history.TryGetValue((shortExchange, opportunity.Symbol), out var shortPayments) ||
            !history.TryGetValue((longExchange, opportunity.Symbol), out var longPayments))
            return null;
        var shortIsA = shortExchange == opportunity.ExchangeA;
        return HistoricalSpreadCalculator.Calculate(
            shortPayments,
            longPayments,
            now,
            shortIsA ? opportunity.FundingIntervalHoursA : opportunity.FundingIntervalHoursB,
            shortIsA ? opportunity.FundingIntervalHoursB : opportunity.FundingIntervalHoursA);
    }

    private static FundingArbitrageDto ToDto(FundingArbitrageOpportunity opportunity, HistoricalSpreadStats? stats) => new(
        opportunity.Symbol.Value,
        opportunity.ExchangeA.Value,
        opportunity.ExchangeB.Value,
        opportunity.BidPriceA,
        opportunity.AskPriceA,
        opportunity.BidPriceB,
        opportunity.AskPriceB,
        opportunity.PriceSpread,
        opportunity.PriceSpreadPercent,
        opportunity.FundingRateA,
        opportunity.FundingRateB,
        opportunity.FundingRateSpread,
        opportunity.AprA,
        opportunity.AprB,
        opportunity.AprSpread,
        opportunity.FundingIntervalHoursA,
        opportunity.FundingIntervalHoursB,
        opportunity.PaymentsA,
        opportunity.PaymentsB,
        opportunity.ShortExchange?.Value,
        opportunity.LongExchange?.Value,
        ExchangeCatalog.GetTradeUrl(opportunity.ExchangeA, opportunity.Symbol),
        ExchangeCatalog.GetTradeUrl(opportunity.ExchangeB, opportunity.Symbol),
        opportunity.NextFundingTimeA,
        opportunity.NextFundingTimeB,
        Round(stats?.Apr1d),
        Round(stats?.Apr3d),
        Round(stats?.Apr7d),
        stats?.PositiveShare7d,
        stats?.HistoryDays,
        opportunity.LastSeenOnUtcA,
        opportunity.LastSeenOnUtcB,
        stats?.PositiveStreakDays,
        opportunity.Volume24hUsdA,
        opportunity.Volume24hUsdB,
        opportunity.OpenInterestUsdA,
        opportunity.OpenInterestUsdB,
        opportunity.FundingRateCapA,
        opportunity.FundingRateCapB,
        opportunity.FundingRateFloorA,
        opportunity.FundingRateFloorB);

    private static decimal? Round(decimal? value) => value is { } number ? Math.Round(number, 4) : null;
}
