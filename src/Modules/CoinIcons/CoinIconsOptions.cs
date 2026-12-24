namespace FundingMonitor.CoinIcons;

public sealed class CoinIconsOptions
{
    public const string SectionName = "CoinIcons";

    /// <summary>Folder for downloaded icons and the saved CoinMarketCap map; empty means the user's local app data.</summary>
    public string? CacheDirectory { get; set; }

    internal string ResolveCacheDirectory() =>
        string.IsNullOrWhiteSpace(CacheDirectory)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create),
                "FundingMonitor", "coin-icons")
            : Path.GetFullPath(CacheDirectory);
}
