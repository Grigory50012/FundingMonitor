using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.EntityFrameworkCore;
using FundingMonitor.HistoricalRates.Persistence;
using FundingMonitor.Positions.Persistence;
using Xunit;

namespace FundingMonitor.ArchitectureTests;

public sealed class CompiledBoundaryTests
{
    private const string CurrentMarketDataModuleReference =
        "public class Probe { public System.Type Value => typeof(FundingMonitor.CurrentMarketData.CurrentMarketDataModule); }";
    private const string HistoricalRatesContextReference =
        "public class Probe { public FundingMonitor.HistoricalRates.Persistence.HistoricalRatesDbContext Value = null!; }";

    [Theory]
    [InlineData("FundingMonitor.Arbitrage", CurrentMarketDataModuleReference, "foreign module")]
    [InlineData("FundingMonitor.CurrentMarketData", "public class Leak { public FundingMonitor.Arbitrage.GetFundingArbitrage.FundingArbitrageDto Value = null!; }", "only the host")]
    [InlineData("FundingMonitor.CurrentMarketData", HistoricalRatesContextReference, "foreign module")]
    [InlineData("FundingMonitor.ExchangeIntegration", HistoricalRatesContextReference, "foreign module")]
    [InlineData("FundingMonitor.ExchangeIntegration.Contracts", "public class Leak { public Microsoft.Extensions.Logging.ILogger Value = null!; }", "framework")]
    [InlineData("FundingMonitor.SharedKernel", "public class Leak { public Microsoft.EntityFrameworkCore.DbContext Value = null!; }", "framework")]
    [InlineData("FundingMonitor.ApiHost", "namespace FundingMonitor.ApiHost.Services; internal class FundingCalculator { public decimal Calculate(decimal rate) => rate * 3; }", "host surface")]
    [InlineData("FundingMonitor.ApiHost", "namespace FundingMonitor.ApiHost.Shared.Middleware; internal class RatesRepository { }", "host surface")]
    [InlineData("FundingMonitor.ApiHost", "public class Program { private class RatesRepository { } }", "host surface")]
    [InlineData("FundingMonitor.CurrentMarketData.Contracts", CurrentMarketDataModuleReference, "foreign module")]
    [InlineData("FundingMonitor.HistoricalRates", CurrentMarketDataModuleReference, "foreign module")]
    [InlineData("FundingMonitor.Positions", CurrentMarketDataModuleReference, "foreign module")]
    [InlineData("FundingMonitor.Arbitrage", "public class Leak { public FundingMonitor.Positions.Persistence.PositionsDbContext Value = null!; }", "foreign module")]
    [InlineData("FundingMonitor.DatabaseMigrator", CurrentMarketDataModuleReference, "foreign module")]
    [InlineData("FundingMonitor.CoinIcons", CurrentMarketDataModuleReference, "foreign module")]
    [InlineData("FundingMonitor.Arbitrage", "public class Leak { public System.Type Module => typeof(FundingMonitor.CoinIcons.CoinIconsModule); }", "CoinIcons")]
    [InlineData("FundingMonitor.ExchangeIntegration", "public class Leak { public FundingMonitor.CurrentMarketData.Contracts.ICurrentMarketDataModule Value = null!; }", "foreign module")]
    [InlineData("FundingMonitor.CurrentMarketData", "public class Leak { public System.Type Module => typeof(FundingMonitor.ExchangeIntegration.ExchangeIntegrationModule); }", "only the host")]
    public void Guard_RejectsCompiledViolationWithoutProjectReference(string assemblyName, string source, string expected)
    {
        var failures = ArchitectureGuard.CheckAssembly(Compile(assemblyName, source));
        Assert.Contains(failures, failure => failure.Contains(expected, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("const string sql = \"SELECT * FROM historical_rates.\\\"InboxMessages\\\"\";")]
    [InlineData("var sql = $\"SELECT * FROM historical_rates.\\\"InboxMessages\\\" WHERE id = {id}\";")]
    [InlineData("const string sql = \"SELECT * FROM public.\\\"Rates\\\"\";")]
    [InlineData("const string sql = \"SET search_path TO historical_rates\";")]
    public void Guard_RejectsForeignSchemaSql(string statement)
    {
        Assert.NotEmpty(ArchitectureGuard.CheckSql($"class Query {{ void Read(int id) {{ {statement} }} }}", "current_rates"));
    }

    [Fact]
    public void Guard_RejectsForeignSchemaInEfModel()
    {
        var builder = new ModelBuilder();
        builder.Entity<SchemaProbe>().ToTable("Rates", "historical_rates").HasKey(entity => entity.Id);
        Assert.NotEmpty(ArchitectureGuard.CheckModel(builder.Model, "current_rates"));
    }

    [Theory]
    [InlineData("view")]
    [InlineData("sequence")]
    public void Guard_RejectsForeignViewOrSequence(string mapping)
    {
        var builder = new ModelBuilder();
        builder.HasDefaultSchema("current_rates");
        if (mapping == "view") builder.Entity<SchemaProbe>().ToView("Rates", "historical_rates");
        else builder.HasSequence<int>("RateSequence", "public");
        Assert.NotEmpty(ArchitectureGuard.CheckModel(builder.Model, "current_rates"));
    }

    [Theory]
    [InlineData("FundingMonitor.CurrentMarketData", "public class Port { public FundingMonitor.ExchangeIntegration.Contracts.IExchangeMarketDataModule Value = null!; }")]
    [InlineData("FundingMonitor.HistoricalRates", "public class Port { public FundingMonitor.ExchangeIntegration.Contracts.IExchangeMarketDataModule Value = null!; }")]
    [InlineData("FundingMonitor.Arbitrage", "public class Port { public FundingMonitor.CurrentMarketData.Contracts.ICurrentMarketDataModule Value = null!; }")]
    [InlineData("FundingMonitor.HistoricalRates", "public class Port { public FundingMonitor.CurrentMarketData.Contracts.ICurrentMarketDataModule Value = null!; }")]
    [InlineData("FundingMonitor.ApiHost", "public class Program { public System.Type CurrentMarketData => typeof(FundingMonitor.CurrentMarketData.CurrentMarketDataModule); }")]
    [InlineData("FundingMonitor.ApiHost", "public class Program { public System.Type ExchangeIntegration => typeof(FundingMonitor.ExchangeIntegration.ExchangeIntegrationModule); }")]
    [InlineData("FundingMonitor.DatabaseMigrator", HistoricalRatesContextReference)]
    [InlineData("FundingMonitor.ApiHost", "public class Program { public void Configure() { System.Action action = () => System.Console.WriteLine(1); action(); } }")]
    public void Guard_AcceptsAllowedCompiledBoundary(string assemblyName, string source) =>
        Assert.Empty(ArchitectureGuard.CheckAssembly(Compile(assemblyName, source)));

    [Fact]
    public void Guard_AcceptsOwnedSqlAndIgnoresComments()
    {
        const string source = """class Query { /* SELECT * FROM historical_rates.Rates */ const string Sql = "SELECT * FROM current_rates.Rates"; }""";
        Assert.Empty(ArchitectureGuard.CheckSql(source, "current_rates"));
    }

    [Fact]
    public void CompiledProductionAssemblies_ObeyModuleLayerAndSurfaceBoundaries()
    {
        var failures = ProductionAssemblies().SelectMany(path => ArchitectureGuard.CheckAssembly(File.ReadAllBytes(path)));
        Assert.True(!failures.Any(), string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void PersistenceImplementations_AreNotPublicModuleApis()
    {
        foreach (var context in new[] { typeof(HistoricalRatesDbContext), typeof(PositionsDbContext) })
        {
            Assert.True(context.IsPublic, "DbContexts remain public for the standalone migrator");
            var repository = context.Assembly.GetTypes().Single(type =>
                type.IsClass && type.Name.EndsWith("Repository", StringComparison.Ordinal));
            Assert.False(repository.IsPublic, $"{repository.FullName} must be internal");
        }
    }

    [Fact]
    public void ContractsAndSharedKernelProjects_DeclareNoFrameworkOrPackageDependencies()
    {
        foreach (var project in Directory.EnumerateFiles(Path.Combine(RepositoryRoot(), "src"), "*.csproj", SearchOption.AllDirectories)
                     .Where(path => path.EndsWith(".Contracts.csproj", StringComparison.Ordinal) || path.EndsWith("FundingMonitor.SharedKernel.csproj", StringComparison.Ordinal)))
        {
            var xml = System.Xml.Linq.XDocument.Load(project);
            Assert.DoesNotContain(xml.Descendants(), element => element.Name.LocalName is "PackageReference" or "FrameworkReference");
        }
    }

    [Fact]
    public void ModulesWithoutPersistence_DoNotReferenceEntityFramework()
    {
        // CurrentMarketData keeps its quotes in memory (ADR 0015); only HistoricalRates owns a schema.
        foreach (var module in new[] { "CurrentMarketData", "ExchangeIntegration", "Arbitrage" })
        {
            var assembly = System.Reflection.Assembly.Load($"FundingMonitor.{module}");
            Assert.DoesNotContain(assembly.GetReferencedAssemblies(),
                reference => reference.Name!.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void ModulePersistence_ModelsAndSqlStayInOwnedSchemas()
    {
        using var history = new HistoricalRatesDbContext(new DbContextOptionsBuilder<HistoricalRatesDbContext>()
            .UseNpgsql("Host=localhost;Database=unused").Options);
        Assert.Empty(ArchitectureGuard.CheckModel(history.Model, "historical_rates"));
        using var positions = new PositionsDbContext(new DbContextOptionsBuilder<PositionsDbContext>()
            .UseNpgsql("Host=localhost;Database=unused").Options);
        Assert.Empty(ArchitectureGuard.CheckModel(positions.Model, "positions"));
        foreach (var (module, schema) in new[] { ("HistoricalRates", "historical_rates"), ("Positions", "positions") })
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepositoryRoot(), "src", "Modules", module), "*.cs", SearchOption.AllDirectories)
                     .Where(path => !path.Split(Path.DirectorySeparatorChar).Any(segment => segment is "bin" or "obj")))
            Assert.Empty(ArchitectureGuard.CheckSql(File.ReadAllText(file), schema).Select(failure => $"{file}: {failure}"));
    }

    private static byte[] Compile(string assemblyName, string source)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Concat(Directory.EnumerateFiles(AppContext.BaseDirectory, "*.dll"))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(path => Path.GetFileNameWithoutExtension(path) != assemblyName)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create(assemblyName, [CSharpSyntaxTree.ParseText(source)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
        return stream.ToArray();
    }

    private static IEnumerable<string> ProductionAssemblies() =>
        Directory.EnumerateFiles(Path.Combine(RepositoryRoot(), "src"), "*.csproj", SearchOption.AllDirectories)
            .Select(path => Path.Combine(AppContext.BaseDirectory, Path.GetFileNameWithoutExtension(path) + ".dll"));

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "FundingMonitor.sln"))) directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException();
    }

    private sealed class SchemaProbe { public int Id { get; set; } }
}
