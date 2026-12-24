using System.Xml.Linq;
using Xunit;

namespace FundingMonitor.ArchitectureTests;

public sealed class ProjectReferenceRulesTests
{
    private static readonly string Root = FindRepositoryRoot();

    [Fact]
    public void ProductionProjects_UseOnlyAllowedReferences()
    {
        var allowed = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["FundingMonitor.SharedKernel"] = [],
            ["FundingMonitor.ApiHost"] =
            [
                "FundingMonitor.ExchangeIntegration",
                "FundingMonitor.CurrentMarketData",
                "FundingMonitor.HistoricalRates",
                "FundingMonitor.Arbitrage",
                "FundingMonitor.Positions",
                "FundingMonitor.CoinIcons"
            ],
            ["FundingMonitor.DatabaseMigrator"] =
            [
                "FundingMonitor.HistoricalRates",
                "FundingMonitor.Positions"
            ]
        };

        allowed["FundingMonitor.ExchangeIntegration.Contracts"] = ["FundingMonitor.SharedKernel"];
        allowed["FundingMonitor.ExchangeIntegration"] =
        [
            "FundingMonitor.ExchangeIntegration.Contracts",
            "FundingMonitor.SharedKernel"
        ];
        allowed["FundingMonitor.CurrentMarketData.Contracts"] = ["FundingMonitor.SharedKernel"];
        allowed["FundingMonitor.HistoricalRates.Contracts"] = ["FundingMonitor.SharedKernel"];
        allowed["FundingMonitor.HistoricalRates"] =
        [
            "FundingMonitor.SharedKernel", "FundingMonitor.ExchangeIntegration.Contracts",
            "FundingMonitor.CurrentMarketData.Contracts", "FundingMonitor.HistoricalRates.Contracts"
        ];
        allowed["FundingMonitor.CurrentMarketData"] =
        [
            "FundingMonitor.CurrentMarketData.Contracts",
            "FundingMonitor.ExchangeIntegration.Contracts",
            "FundingMonitor.SharedKernel"
        ];
        allowed["FundingMonitor.Arbitrage"] =
        [
            "FundingMonitor.SharedKernel",
            "FundingMonitor.CurrentMarketData.Contracts",
            "FundingMonitor.HistoricalRates.Contracts"
        ];

        // Positions joins its positions with market data in the frontend, not through other modules (ADR 0018).
        allowed["FundingMonitor.Positions"] = ["FundingMonitor.SharedKernel"];
        allowed["FundingMonitor.CoinIcons"] = ["FundingMonitor.SharedKernel"];

        foreach (var (project, expected) in allowed)
        {
            var actual = ReadReferences(project);
            Assert.Equal(expected.Order(), actual.Order());
        }
    }

    [Fact]
    public void ExchangeSdkPackages_AreOwnedOnlyByExchangeIntegration()
    {
        var sdkPackages = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Binance.Net",
            "Bybit.Net",
            "JK.OKX.Net"
        };

        var owners = Directory
            .EnumerateFiles(Path.Combine(Root, "src", "Modules"), "*.csproj", SearchOption.AllDirectories)
            .Select(path => (Path: path, Document: XDocument.Load(path)))
            .Where(item => item.Document.Descendants("PackageReference")
                .Any(reference => sdkPackages.Contains(reference.Attribute("Include")?.Value ?? string.Empty)))
            .Select(item => Path.GetFileNameWithoutExtension(item.Path))
            .ToArray();

        Assert.Equal(["FundingMonitor.ExchangeIntegration"], owners);
    }

    [Fact]
    public void ArbitrageProjects_HaveNoPersistenceDependenciesOrTypes()
    {
        var arbitrageRoot = Path.Combine(Root, "src", "Modules", "Arbitrage");
        var forbiddenPackages = new[] { "EntityFrameworkCore", "Npgsql" };

        foreach (var projectFile in Directory.EnumerateFiles(
                     arbitrageRoot, "*.csproj", SearchOption.AllDirectories))
        {
            var project = File.ReadAllText(projectFile);
            Assert.DoesNotContain(forbiddenPackages, package =>
                project.Contains(package, StringComparison.OrdinalIgnoreCase));
        }

        var forbiddenSourceTokens = new[] { "DbContext", "DbSet<" };
        foreach (var sourceFile in Directory
                     .EnumerateFiles(arbitrageRoot, "*.cs", SearchOption.AllDirectories)
                     .Where(path => !IsBuildOutput(path)))
        {
            var source = File.ReadAllText(sourceFile);
            Assert.DoesNotContain(forbiddenSourceTokens, token =>
                source.Contains(token, StringComparison.Ordinal));
        }
    }

    private static string[] ReadReferences(string projectName)
    {
        var projectFile = Directory
            .EnumerateFiles(Path.Combine(Root, "src"), $"{projectName}.csproj", SearchOption.AllDirectories)
            .Single();
        var document = XDocument.Load(projectFile);
        return document.Descendants("ProjectReference")
            // MSBuild paths use '\' even on Unix, where Path does not treat it as a separator.
            .Select(node => Path.GetFileNameWithoutExtension(node.Attribute("Include")!.Value.Replace('\\', '/')))
            .ToArray();
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "FundingMonitor.sln")))
            directory = directory.Parent;
        return directory?.FullName
               ?? throw new DirectoryNotFoundException("FundingMonitor repository root was not found.");
    }

    private static bool IsBuildOutput(string path) =>
        path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Any(segment => segment is "bin" or "obj");
}
