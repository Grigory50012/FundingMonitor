namespace FundingMonitor.SharedKernel;

/// <summary>
/// What a contract tracks, as the exchange labels it. TradFi contracts (stocks, ETFs, commodities)
/// follow the hours of their home market and can stay apart from other exchanges for a long time,
/// so they are judged differently from crypto. Unknown or unlabelled counts as crypto.
/// </summary>
public enum AssetType
{
    Crypto,
    /// <summary>Stocks and ETFs, including tokenized stocks.</summary>
    Stock,
    Commodity,
    /// <summary>Currencies and pre-IPO contracts.</summary>
    Other
}

public static class AssetTypes
{
    /// <summary>
    /// Whether the contract tracks a traditional asset. Legs pair only within one class: the same ticker
    /// is a coin on one exchange and a stock on another (BB, C, CVX, FORM, ON, QNT). Within TradFi the
    /// exact type may differ by exchange (pre-IPO labelled a stock), so it does not split pairs.
    /// </summary>
    public static bool IsTradFi(this AssetType type) => type != AssetType.Crypto;

    /// <summary>The name in the API: crypto, stock, commodity or other.</summary>
    public static string ToApiName(this AssetType type) => type.ToString().ToLowerInvariant();

    /// <summary>Reads an API name, case ignored; a missing value gives null (no filter).</summary>
    public static bool TryParse(string? value, out AssetType? type)
    {
        type = null;
        if (string.IsNullOrWhiteSpace(value))
            return true;
        foreach (var candidate in Enum.GetValues<AssetType>())
        {
            if (string.Equals(candidate.ToApiName(), value.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                type = candidate;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Type of a pair whose legs the exchanges label differently: the more specific label wins, so a
    /// crypto leg yields to the other one, and pre-IPO or currency (Other) wins over a stock label.
    /// </summary>
    public static AssetType Combine(AssetType a, AssetType b) =>
        a == b ? a : Specificity(a) >= Specificity(b) ? a : b;

    private static int Specificity(AssetType type) => type switch
    {
        AssetType.Other => 3,
        AssetType.Commodity => 2,
        AssetType.Stock => 1,
        _ => 0
    };
}
