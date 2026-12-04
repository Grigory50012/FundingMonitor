using FundingMonitor.SharedKernel;

namespace FundingMonitor.Arbitrage.GetFundingArbitrage;

public sealed class GetFundingArbitrageHandler
{
    private readonly FundingArbitrageDetector _detector;

    internal GetFundingArbitrageHandler(FundingArbitrageDetector detector)
    {
        _detector = detector;
    }

    internal async Task<IReadOnlyList<FundingArbitrageDto>> HandleAsync(
        GetFundingArbitrageQuery query,
        CancellationToken cancellationToken)
    {
        var opportunities = await _detector.DetectAsync(cancellationToken);
        return ApplyFilters(opportunities, query).Select(ToDto).ToList().AsReadOnly();
    }

    private static IEnumerable<FundingArbitrageOpportunity> ApplyFilters(
        IReadOnlyList<FundingArbitrageOpportunity> opportunities,
        GetFundingArbitrageQuery query)
    {
        IEnumerable<FundingArbitrageOpportunity> filtered = opportunities;

        filtered = filtered.Where(opportunity =>
            ArbitragePair.Matches(opportunity.Symbol, opportunity.ExchangeA, opportunity.ExchangeB,
                query.Symbol, query.Exchanges));

        if (query.MinAprPercent is { } minAprPercent)
            filtered = filtered.Where(opportunity => opportunity.AprSpread >= minAprPercent);

        if (query.MaxAdversePriceSpreadPercent is { } maxAdverseSpreadPercent)
            filtered = filtered.Where(opportunity => opportunity.PriceSpreadPercent >= -maxAdverseSpreadPercent);

        if (query.SameFundingIntervalOnly)
            filtered = filtered.Where(opportunity =>
                opportunity.FundingIntervalHoursA is > 0 &&
                opportunity.FundingIntervalHoursA == opportunity.FundingIntervalHoursB);

        return filtered.OrderByDescending(opportunity => opportunity.AprSpread);
    }

    private static FundingArbitrageDto ToDto(FundingArbitrageOpportunity opportunity) => new(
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
        opportunity.NextFundingTimeB);
}
