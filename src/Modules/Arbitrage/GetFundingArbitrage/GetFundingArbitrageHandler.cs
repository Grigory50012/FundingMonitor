using FundingMonitor.Arbitrage.FundingHistory;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.Arbitrage.GetFundingArbitrage;

/// <summary>A funding opportunity of the snapshot with its response row, built once per snapshot.</summary>
internal sealed record FundingArbitrageEntry(FundingArbitrageOpportunity Opportunity, FundingArbitrageDto Dto);

public sealed class GetFundingArbitrageHandler
{
    private readonly ArbitrageQuotes _quotes;
    private readonly TimeProvider _timeProvider;

    internal GetFundingArbitrageHandler(ArbitrageQuotes quotes, TimeProvider? timeProvider = null)
    {
        _quotes = quotes;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    internal async Task<IReadOnlyList<FundingArbitrageDto>> HandleAsync(
        GetFundingArbitrageQuery query,
        CancellationToken cancellationToken)
    {
        var snapshot = await _quotes.GetSnapshotAsync(cancellationToken);
        var now = _timeProvider.GetUtcNow();
        // The snapshot is already sorted by APR spread; filtering keeps the order.
        return snapshot.Funding
            .Where(entry => entry.Opportunity.IsOpen(now) && Matches(entry.Opportunity, query))
            .Select(entry => entry.Dto)
            .ToList()
            .AsReadOnly();
    }

    /// <summary>
    /// Opportunities of all pairs with their history statistics, best APR spread first. Equal rates earn
    /// nothing, so such pairs are never an entry, whatever the filters.
    /// </summary>
    internal static IReadOnlyList<FundingArbitrageEntry> Build(
        IReadOnlyList<ArbitragePair> pairs,
        FundingHistory.FundingHistory history,
        DateTimeOffset now) =>
        pairs
            .Select(pair => FundingArbitrageOpportunity.TryCreate(pair, now))
            .OfType<FundingArbitrageOpportunity>()
            .Where(opportunity => opportunity.AprSpread != 0m)
            .OrderByDescending(opportunity => opportunity.AprSpread)
            .Select(opportunity => new FundingArbitrageEntry(
                opportunity, ToDto(opportunity, Stats(opportunity, history.Payments, now))))
            .ToArray();

    /// <summary>
    /// The row of one pair with the given sides, for an open position: it stays while both legs are
    /// quoted, even when the prices have converged, the rates have turned or a leg has just paid.
    /// Null when the pair is not quoted now.
    /// </summary>
    internal async Task<FundingArbitrageDto?> HandlePairAsync(GetFundingPairQuery query, CancellationToken cancellationToken)
    {
        var snapshot = await _quotes.GetSnapshotAsync(cancellationToken);
        var now = _timeProvider.GetUtcNow();
        return snapshot.Pairs
            .Where(pair => pair.Coin == query.Symbol && query.Matches(pair))
            .Select(pair => FundingArbitrageOpportunity.TryCreateDirected(pair, query.ShortExchange))
            .OfType<FundingArbitrageOpportunity>()
            .Select(opportunity => ToDto(opportunity, Stats(opportunity, snapshot.Version.History.Payments, now)))
            .FirstOrDefault();
    }

    private static bool Matches(FundingArbitrageOpportunity opportunity, GetFundingArbitrageQuery query) =>
        opportunity.Pair.Matches(query.Symbol, query.Exchanges, query.AssetType) &&
        opportunity.Pair.HasVolume(query.MinVolume24hUsd) &&
        (query.MinAprPercent is not { } minApr || opportunity.AprSpread >= minApr) &&
        (query.MaxAdversePriceSpreadPercent is not { } maxAdverse || opportunity.PriceSpreadPercent >= -maxAdverse) &&
        (!query.SameFundingIntervalOnly || opportunity.FundingIntervalHoursA == opportunity.FundingIntervalHoursB);

    private static HistoricalSpreadStats? Stats(
        FundingArbitrageOpportunity opportunity,
        IReadOnlyDictionary<(ExchangeId, Symbol), FundingPoint[]> history,
        DateTimeOffset now)
    {
        // History is stored per exchange symbol, which may differ from the coin (1000PEPE-USDT).
        if (!history.TryGetValue((opportunity.Short.Exchange, opportunity.Short.Symbol), out var shortPayments) ||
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
            b.FundingRateFloor,
            a.DelistingOnUtc,
            b.DelistingOnUtc,
            opportunity.Pair.AssetType.ToApiName(),
            a.MarkPrice,
            b.MarkPrice,
            a.FundingRateHeld,
            b.FundingRateHeld);
    }

    private static decimal? Round(decimal? value) => value is { } number ? Math.Round(number, 4) : null;
}
