using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.Arbitrage.GetFuturesArbitrage;

public sealed class GetFuturesArbitrageHandler
{
    private readonly ArbitrageQuotes _quotes;

    internal GetFuturesArbitrageHandler(ArbitrageQuotes quotes) => _quotes = quotes;

    internal async Task<IReadOnlyList<FuturesArbitrageDto>> HandleAsync(
        GetFuturesArbitrageQuery query, CancellationToken cancellationToken)
    {
        var (_, pairs) = await _quotes.GetPairsAsync(cancellationToken);
        var opportunities = new List<FuturesArbitrageDto>();
        foreach (var (a, b) in pairs)
        {
            if (!ArbitragePair.Matches(a.Symbol, a.Exchange, b.Exchange, query.Symbol, query.Exchanges) ||
                !ArbitragePair.HasVolume(a.Volume24hUsd, b.Volume24hUsd, query.MinVolume24hUsd))
                continue;

            var spreadShortA = a.BidPrice!.Value - b.AskPrice!.Value;
            var spreadShortB = b.BidPrice!.Value - a.AskPrice!.Value;
            var (shortRate, longRate) = spreadShortA >= spreadShortB ? (a, b) : (b, a);
            var spread = Math.Max(spreadShortA, spreadShortB);
            if (spread <= 0m)
                continue;

            var spreadPercent = ArbitragePair.CalculatePriceSpreadPercent(
                shortRate.BidPrice!.Value, longRate.AskPrice!.Value);
            var aprSpread = GetApr(shortRate) - GetApr(longRate);
            if (query.MinPriceSpreadPercent is { } minSpread && spreadPercent < minSpread)
                continue;
            if (query.MaxAdverseAprPercent is { } maxExpense && (aprSpread is null || aprSpread < -maxExpense))
                continue;

            opportunities.Add(new FuturesArbitrageDto(
                a.Symbol.Value, a.Exchange.Value, b.Exchange.Value,
                a.BidPrice.Value, a.AskPrice.Value, b.BidPrice.Value, b.AskPrice.Value,
                spread, spreadPercent, aprSpread, shortRate.Exchange.Value, longRate.Exchange.Value,
                ExchangeCatalog.GetTradeUrl(a.Exchange, a.Symbol),
                ExchangeCatalog.GetTradeUrl(b.Exchange, b.Symbol),
                a.Volume24hUsd, b.Volume24hUsd, a.OpenInterestUsd, b.OpenInterestUsd));
        }

        return opportunities.OrderByDescending(opportunity => opportunity.PriceSpreadPercent).ToList().AsReadOnly();
    }

    private static decimal? GetApr(CurrentMarketDataView rate) =>
        rate is { FundingRate: not null, FundingIntervalHours: > 0 } ? rate.Apr : null;
}
