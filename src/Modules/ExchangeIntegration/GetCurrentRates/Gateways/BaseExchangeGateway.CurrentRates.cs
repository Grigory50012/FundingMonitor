using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal abstract partial class BaseExchangeGateway
{
    protected CurrentRateSnapshot CreateCurrentRate(
        string exchangeSymbol,
        decimal markPrice,
        decimal indexPrice,
        decimal? fundingRate,
        DateTime? nextFundingTime,
        int? fundingIntervalHours,
        decimal? bidPrice,
        decimal? askPrice)
    {
        var validQuote = bidPrice is > 0m && askPrice is > 0m && bidPrice <= askPrice;
        return new(
            Exchange,
            ExchangeCatalog.NormalizeSymbol(Exchange, exchangeSymbol),
            markPrice,
            indexPrice,
            fundingRate,
            fundingIntervalHours,
            nextFundingTime is null ? null : AsUtc(nextFundingTime.Value),
            TimeProvider.GetUtcNow(),
            validQuote ? bidPrice : null,
            validQuote ? askPrice : null);
    }

    protected async Task<Dictionary<string, (decimal? Bid, decimal? Ask)>> GetQuotesAsync(
        Func<Task<Dictionary<string, (decimal? Bid, decimal? Ask)>>> collect,
        CancellationToken token)
    {
        var result = await ExecuteAsync("GetQuotes", _ => collect(), token);
        return result.Value ?? new(StringComparer.OrdinalIgnoreCase);
    }
}
