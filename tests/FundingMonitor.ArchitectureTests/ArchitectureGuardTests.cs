using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FundingMonitor.ArchitectureTests;

/// <summary>
/// The guard itself: a deliberate violation must be reported, otherwise <see cref="ModuleBoundaryTests"/>
/// would pass whatever the production code does.
/// </summary>
public sealed class ArchitectureGuardTests
{
    private const string CurrentMarketDataModuleReference =
        "public class Probe { public System.Type Value => typeof(FundingMonitor.CurrentMarketData.CurrentMarketDataModule); }";
    private const string HistoricalRatesContextReference =
        "public class Probe { public FundingMonitor.HistoricalRates.Persistence.HistoricalRatesDbContext Value = null!; }";
    private const string ExchangeContractReference =
        "public class Probe { public FundingMonitor.ExchangeIntegration.Contracts.IExchangeMarketDataModule Value = null!; }";

    [Theory]
    // Another module's implementation, from a module, contracts and the migrator.
    [InlineData("FundingMonitor.Arbitrage", CurrentMarketDataModuleReference, "approved matrix")]
    [InlineData("FundingMonitor.CurrentMarketData", HistoricalRatesContextReference, "approved matrix")]
    [InlineData("FundingMonitor.CurrentMarketData.Contracts", CurrentMarketDataModuleReference, "approved matrix")]
    [InlineData("FundingMonitor.DatabaseMigrator", CurrentMarketDataModuleReference, "approved matrix")]
    // Contracts that this module may not use.
    [InlineData("FundingMonitor.Positions", ExchangeContractReference, "approved matrix")]
    // A project missing from the matrix.
    [InlineData("FundingMonitor.Unreviewed", ExchangeContractReference, "approved matrix")]
    [InlineData("FundingMonitor.ExchangeIntegration.Contracts", "public class Leak { public Microsoft.Extensions.Logging.ILogger Value = null!; }", "framework")]
    [InlineData("FundingMonitor.SharedKernel", "public class Leak { public Microsoft.EntityFrameworkCore.DbContext Value = null!; }", "framework")]
    [InlineData("FundingMonitor.ApiHost", "namespace FundingMonitor.ApiHost.Services; internal class FundingCalculator { }", "host surface")]
    [InlineData("FundingMonitor.ApiHost", "public class Program { private class RatesRepository { } }", "host surface")]
    public void CheckAssembly_RejectsViolation(string assemblyName, string source, string expected)
    {
        var failures = ArchitectureGuard.CheckAssembly(Compile(assemblyName, source));
        Assert.Contains(failures, failure => failure.Contains(expected, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("FundingMonitor.CurrentMarketData", ExchangeContractReference)]
    [InlineData("FundingMonitor.ApiHost", "public class Program { public System.Type CurrentMarketData => typeof(FundingMonitor.CurrentMarketData.CurrentMarketDataModule); }")]
    [InlineData("FundingMonitor.DatabaseMigrator", HistoricalRatesContextReference)]
    // Compiler-generated closures are not host types.
    [InlineData("FundingMonitor.ApiHost", "public class Program { public void Configure() { System.Action action = () => System.Console.WriteLine(1); action(); } }")]
    public void CheckAssembly_AcceptsAllowedDependency(string assemblyName, string source) =>
        Assert.Empty(ArchitectureGuard.CheckAssembly(Compile(assemblyName, source)));

    [Theory]
    [InlineData("const string sql = \"SELECT * FROM historical_rates.\\\"Rates\\\"\";")]
    [InlineData("var sql = $\"SELECT * FROM historical_rates.\\\"Rates\\\" WHERE id = {id}\";")]
    [InlineData("const string sql = \"SELECT * FROM public.\\\"Rates\\\"\";")]
    [InlineData("const string sql = \"SET search_path TO positions\";")]
    public void CheckSql_RejectsForeignSchema(string statement) =>
        Assert.NotEmpty(ArchitectureGuard.CheckSql($"class Query {{ void Read(int id) {{ {statement} }} }}", "positions"));

    [Fact]
    public void CheckSql_AcceptsOwnedSchemaAndIgnoresComments()
    {
        const string source = """class Query { /* SELECT * FROM historical_rates.Rates */ const string Sql = "SELECT * FROM positions.Positions"; }""";
        Assert.Empty(ArchitectureGuard.CheckSql(source, "positions"));
    }

    [Theory]
    [InlineData("table")]
    [InlineData("view")]
    [InlineData("sequence")]
    public void CheckModel_RejectsForeignSchema(string mapping)
    {
        var builder = new ModelBuilder();
        builder.HasDefaultSchema("positions");
        if (mapping == "table") builder.Entity<SchemaProbe>().ToTable("Rates", "historical_rates");
        else if (mapping == "view") builder.Entity<SchemaProbe>().ToView("Rates", "historical_rates");
        else builder.HasSequence<int>("RateSequence", "public");
        Assert.NotEmpty(ArchitectureGuard.CheckModel(builder.Model, "positions"));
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

    private sealed class SchemaProbe { public int Id { get; set; } }
}
