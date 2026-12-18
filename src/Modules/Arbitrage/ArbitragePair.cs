using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.Arbitrage;

/// <summary>
/// Two quotes of one coin on different exchanges. The exchanges may name the coin differently and
/// list it per a different number of units (1000PEPE and PEPE), so prices are compared per one coin.
/// </summary>
internal sealed record ArbitragePair(CurrentMarketDataView A, CurrentMarketDataView B)
{
    /// <summary>The coin under its common name, the same for both legs.</summary>
    public Symbol Coin { get; } = Resolve(A).Coin;
    public int MultiplierA { get; } = Resolve(A).Multiplier;
    public int MultiplierB { get; } = Resolve(B).Multiplier;

    /// <summary>The common coin of a quote and its units per symbol unit, by the exchange's label of it.</summary>
    internal static (Symbol Coin, int Multiplier) Resolve(CurrentMarketDataView leg) =>
        ExchangeCatalog.ResolveCoin(leg.Exchange, leg.Symbol, leg.AssetType);

    /// <summary>What the pair tracks; when the exchanges label the legs differently, the more specific label.</summary>
    public AssetType AssetType { get; } = AssetTypes.Combine(A.AssetType, B.AssetType);

    public int MultiplierOf(CurrentMarketDataView leg) => ReferenceEquals(leg, A) ? MultiplierA : MultiplierB;

    /// <summary>Price of one coin: the exchange quotes its symbol, which may stand for many coins.</summary>
    public decimal PerCoin(CurrentMarketDataView leg, decimal price) => price / MultiplierOf(leg);

    internal static decimal CalculatePriceSpreadPercent(decimal bidShort, decimal askLong) =>
        100m * (bidShort - askLong) / ((bidShort + askLong) / 2m);

    /// <summary>
    /// Both legs traded at least the given USD amount in 24 hours. A leg with unknown volume
    /// does not pass: the filter promises enough volume, which cannot be checked.
    /// </summary>
    internal bool HasVolume(decimal? minVolume24hUsd) =>
        minVolume24hUsd is not { } min || (A.Volume24hUsd >= min && B.Volume24hUsd >= min);

    /// <summary>
    /// The pair is of the requested asset type, both exchanges are among the requested ones, and the requested symbol names the coin or
    /// either exchange symbol, with or without the quote (PEPE, PEPE-USDT, 1000PEPE, PUMPFUN).
    /// </summary>
    internal bool Matches(string? requestedSymbol, IReadOnlyCollection<ExchangeId>? exchanges, AssetType? assetType = null)
    {
        if (assetType is { } type && AssetType != type)
            return false;

        if (exchanges is { Count: > 0 } && (!exchanges.Contains(A.Exchange) || !exchanges.Contains(B.Exchange)))
            return false;

        if (string.IsNullOrWhiteSpace(requestedSymbol))
            return true;

        var requested = requestedSymbol.Trim();
        return new[] { Coin, A.Symbol, B.Symbol }.Any(symbol =>
            symbol.Value.Equals(requested, StringComparison.OrdinalIgnoreCase) ||
            symbol.Value[..symbol.Value.IndexOf('-')].Equals(requested, StringComparison.OrdinalIgnoreCase));
    }
}
