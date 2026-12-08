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
        var filtered = opportunities.Where(opportunity =>
            opportunity.Pair.Matches(query.Symbol, query.Exchanges) &&
            // Equal rates earn nothing: such pairs are never an entry, whatever the other filters.
            opportunity.AprSpread != 0m &&
            opportunity.Pair.HasVolume(query.MinVolume24hUsd));

        if (query.MinAprPercent is { } minAprPercent)
            filtered = filtered.Where(opportunity => opportunity.AprSpread >= minAprPercent);

        if (query.MaxAdversePriceSpreadPercent is { } maxAdverseSpreadPercent)
            filtered = filtered.Where(opportunity => opportunity.PriceSpreadPercent >= -maxAdverseSpreadPercent);

        if (query.SameFundingIntervalOnly)
            filtered = filtered.Where(opportunity =>
                opportunity.FundingIntervalHoursA == opportunity.FundingIntervalHoursB);

        return filtered.OrderByDescending(opportunity => opportunity.AprSpread);
    }

    private static HistoricalSpreadStats? Stats(
        FundingArbitrageOpportunity opportunity,
        IReadOnlyDictionary<(ExchangeId, Symbol), FundingPoint[]>? history,
        DateTimeOffset now)
    {
        // History is stored per exchange symbol, which may differ from the coin (1000PEPE-USDT).
        if (history is null ||
            !history.TryGetValue((opportunity.Short.Exchange, opportunity.Short.Symbol), out var shortPayments) ||
            !history.TryGetValue((opportunity.Long.Exchange, opportunity.Long.Symbol), out var longPayments))
            return null;
        return HistoricalSpreadCalculator.Calculate(
            shortPayments,
            longPayments,
            now,
            opportunity.Short.FundingIntervalHours,
            opportunity.Long.FundingIntervalHours);
    }

    private static FundingArbitrageDto ToDto(FundingArbitrageOpportunity opportunity, HistoricalSpreadStats? stats)
    {
        var (a, b) = (opportunity.A, opportunity.B);
        return new FundingArbitrageDto(
            opportunity.Symbol.Value,
            a.Exchange.Value,
            b.Exchange.Value,
            a.Symbol.Value,
            b.Symbol.Value,
            opportunity.Pair.MultiplierA,
            opportunity.Pair.MultiplierB,
            a.BidPrice!.Value,
            a.AskPrice!.Value,
            b.BidPrice!.Value,
            b.AskPrice!.Value,
            opportunity.PriceSpread,
            opportunity.PriceSpreadPercent,
            opportunity.FundingRateA,
            opportunity.FundingRateB,
            opportunity.FundingRateSpread,
            a.Apr,
            b.Apr,
            opportunity.AprSpread,
            opportunity.FundingIntervalHoursA,
            opportunity.FundingIntervalHoursB,
            opportunity.PaymentsA,
            opportunity.PaymentsB,
            opportunity.Short.Exchange.Value,
            opportunity.Long.Exchange.Value,
            ExchangeCatalog.GetTradeUrl(a.Exchange, a.Symbol),
            ExchangeCatalog.GetTradeUrl(b.Exchange, b.Symbol),
            a.NextFundingTime!.Value,
            b.NextFundingTime!.Value,
            Round(stats?.Apr1d),
            Round(stats?.Apr3d),
            Round(stats?.Apr7d),
            stats?.PositiveShare7d,
            stats?.HistoryDays,
            a.LastSeenOnUtc,
            b.LastSeenOnUtc,
            stats?.PositiveStreakDays,
            a.Volume24hUsd,
            b.Volume24hUsd,
            a.OpenInterestUsd,
            b.OpenInterestUsd,
            a.FundingRateCap,
            b.FundingRateCap,
            a.FundingRateFloor,
            b.FundingRateFloor);
    }

    private static decimal? Round(decimal? value) => value is { } number ? Math.Round(number, 4) : null;
}
