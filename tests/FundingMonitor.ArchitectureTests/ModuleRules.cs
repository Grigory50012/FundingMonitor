namespace FundingMonitor.ArchitectureTests;

/// <summary>
/// The approved dependencies between production projects (ADR 0012), the only list of them: project files,
/// compiled assemblies and test projects are all checked against it. A new project has to be added here.
/// </summary>
internal static class ModuleRules
{
    public const string SharedKernel = "FundingMonitor.SharedKernel";
    public const string ApiHost = "FundingMonitor.ApiHost";
    public const string DatabaseMigrator = "FundingMonitor.DatabaseMigrator";
    private const string ExchangeIntegration = "FundingMonitor.ExchangeIntegration";
    private const string CurrentMarketData = "FundingMonitor.CurrentMarketData";
    private const string HistoricalRates = "FundingMonitor.HistoricalRates";
    private const string Arbitrage = "FundingMonitor.Arbitrage";
    private const string Positions = "FundingMonitor.Positions";
    private const string CoinIcons = "FundingMonitor.CoinIcons";
    private const string Contracts = ".Contracts";

    public static IReadOnlyDictionary<string, string[]> AllowedReferences { get; } = new Dictionary<string, string[]>
    {
        [SharedKernel] = [],
        [ExchangeIntegration + Contracts] = [SharedKernel],
        [CurrentMarketData + Contracts] = [SharedKernel],
        [HistoricalRates + Contracts] = [SharedKernel],
        [ExchangeIntegration] = [SharedKernel, ExchangeIntegration + Contracts],
        [CurrentMarketData] = [SharedKernel, CurrentMarketData + Contracts, ExchangeIntegration + Contracts],
        [HistoricalRates] =
            [SharedKernel, HistoricalRates + Contracts, ExchangeIntegration + Contracts, CurrentMarketData + Contracts],
        [Arbitrage] = [SharedKernel, CurrentMarketData + Contracts, HistoricalRates + Contracts],
        // Positions joins its positions with market data in the frontend, not through other modules (ADR 0018).
        [Positions] = [SharedKernel],
        [CoinIcons] = [SharedKernel],
        [ApiHost] = [ExchangeIntegration, CurrentMarketData, HistoricalRates, Arbitrage, Positions, CoinIcons],
        [DatabaseMigrator] = [HistoricalRates, Positions]
    };

    /// <summary>Modules that own a database schema; the others must not reference EF Core.</summary>
    public static IReadOnlyDictionary<string, string> OwnedSchemas { get; } = new Dictionary<string, string>
    {
        [HistoricalRates] = "historical_rates",
        [Positions] = "positions"
    };
}
