using FundingMonitor.ExchangeIntegration.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.ExchangeIntegration.Gateways;

internal abstract partial class BaseExchangeGateway
{
    protected CurrentRateSnapshot CreateCurrentRate(
        string exchangeSymbol,
        decimal? markPrice,
        decimal? fundingRate,
        DateTime? nextFundingTime,
        int? fundingIntervalHours,
        decimal? bidPrice,
        decimal? askPrice,
        decimal? volume24hUsd = null,
        decimal? openInterestUsd = null,
        decimal? fundingRateCap = null,
        decimal? fundingRateFloor = null,
        InstrumentStatus? instrument = null)
    {
        var validQuote = bidPrice is > 0m && askPrice is > 0m && bidPrice <= askPrice;
        return new(
            Exchange,
            ExchangeCatalog.NormalizeSymbol(Exchange, exchangeSymbol),
            markPrice is > 0m ? markPrice : null,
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
            fundingRateFloor is < 0m ? fundingRateFloor : null,
            instrument?.DelistingOnUtc,
            instrument?.AssetType ?? AssetType.Crypto);
    }

    /// <summary>
    /// Whether the symbol is listed as trading. An unknown catalog or a symbol missing from it (listed
    /// after the last read) counts as trading, so a failed instrument request hides nothing.
    /// </summary>
    protected static bool IsTrading(IReadOnlyDictionary<string, InstrumentStatus>? catalog, string symbol, out InstrumentStatus? state)
    {
        state = catalog is not null && catalog.TryGetValue(symbol, out var known) ? known : null;
        return state?.Trading ?? true;
    }

    /// <summary>The contracts the catalog lists as trading; null when the catalog is unknown.</summary>
    protected IReadOnlySet<Symbol>? TradingSymbols(IReadOnlyDictionary<string, InstrumentStatus>? catalog) =>
        catalog?
            .Where(item => item.Value.Trading && ExchangeCatalog.IsValidSymbol(Exchange, item.Key))
            .Select(item => ExchangeCatalog.NormalizeSymbol(Exchange, item.Key))
            .ToHashSet();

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
