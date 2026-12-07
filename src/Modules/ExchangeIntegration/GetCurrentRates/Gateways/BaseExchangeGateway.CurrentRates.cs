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
        decimal? askPrice,
        decimal? volume24hUsd = null,
        decimal? openInterestUsd = null,
        decimal? fundingRateCap = null,
        decimal? fundingRateFloor = null)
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
            validQuote ? askPrice : null,
            volume24hUsd is >= 0m ? volume24hUsd : null,
            openInterestUsd is >= 0m ? openInterestUsd : null,
            // Limits of the funding rate per payment: a positive cap and a negative floor.
            fundingRateCap is > 0m ? fundingRateCap : null,
            fundingRateFloor is < 0m ? fundingRateFloor : null);
    }

    /// <summary>Converts an amount in coins to USD at the given price; null when either is unknown.</summary>
    protected static decimal? ToUsd(decimal? coins, decimal? price) =>
        coins is { } amount && price is > 0m ? amount * price.Value : null;

    /// <summary>
    /// Data that only enriches the rates (quotes, volume, open interest): a failure is logged
    /// and gives an empty map, so the rates are still collected.
    /// </summary>
    protected async Task<Dictionary<string, T>> GetOptionalAsync<T>(
        string operation,
        Func<Task<Dictionary<string, T>>> collect,
        CancellationToken token)
    {
        var result = await ExecuteAsync(operation, _ => collect(), token);
        return result.Value ?? new(StringComparer.OrdinalIgnoreCase);
    }
}
