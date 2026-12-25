using System.Reflection;
using FundingMonitor.HistoricalRates.Persistence;
using FundingMonitor.Positions.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FundingMonitor.ArchitectureTests;

/// <summary>The production and test projects against <see cref="ModuleRules"/> (ADR 0012).</summary>
public sealed class ModuleBoundaryTests
{
    [Fact]
    public void ProductionProjects_ReferenceExactlyTheApprovedProjects()
    {
        // Both ways: a new project without rules fails as well as a rule without a project.
        Assert.Equal(ModuleRules.AllowedReferences.Keys.Order(StringComparer.Ordinal),
            Repository.ProductionProjects.Select(project => project.Name));
        Assert.All(Repository.ProductionProjects, project => Assert.Equal(
            ModuleRules.AllowedReferences[project.Name].Order(StringComparer.Ordinal),
            project.ProjectReferences.Order(StringComparer.Ordinal)));
    }

    [Fact]
    public void CompiledAssemblies_UseOnlyApprovedDependencies()
    {
        // Project references are transitive, so code can use a project its own file does not name.
        var failures = Repository.ProductionProjects
            .SelectMany(project => ArchitectureGuard.CheckAssembly(File.ReadAllBytes(project.AssemblyFile)));
        Assert.Empty(failures);
    }

    [Fact]
    public void ContractsAndSharedKernel_DeclareNoFrameworkOrPackages() =>
        Assert.All(
            Repository.ProductionProjects.Where(project => project.IsContracts || project.Name == ModuleRules.SharedKernel),
            project => Assert.Empty(project.PackageReferences.Concat(project.FrameworkReferences)));

    [Fact]
    public void ExchangeSdkPackages_AreOwnedOnlyByExchangeIntegration()
    {
        string[] sdkPackages = ["Binance.Net", "Bybit.Net", "JK.OKX.Net"];
        var owners = Repository.ProductionProjects
            .Where(project => project.PackageReferences.Intersect(sdkPackages, StringComparer.OrdinalIgnoreCase).Any())
            .Select(project => project.Name);
        Assert.Equal(["FundingMonitor.ExchangeIntegration"], owners);
    }

    [Fact]
    public void ModulesWithoutSchema_DoNotReferenceEntityFrameworkOrNpgsql()
    {
        var modules = Repository.Modules.Where(module => !ModuleRules.OwnedSchemas.ContainsKey(module.Name)).ToArray();
        Assert.NotEmpty(modules);
        Assert.All(modules, module => Assert.DoesNotContain(
            Assembly.LoadFrom(module.AssemblyFile).GetReferencedAssemblies().Select(reference => reference.Name!)
                .Concat(module.PackageReferences),
            name => name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) ||
                    name.StartsWith("Npgsql", StringComparison.Ordinal)));
    }

    [Fact]
    public void Repositories_AreNotPublicModuleApis()
    {
        foreach (var context in new[] { typeof(HistoricalRatesDbContext), typeof(PositionsDbContext) })
        {
            var repository = context.Assembly.GetTypes().Single(type =>
                type.IsClass && type.Name.EndsWith("Repository", StringComparison.Ordinal));
            Assert.False(repository.IsPublic, $"{repository.FullName} must be internal");
        }
    }

    [Fact]
    public void ModelsAndSql_StayInTheOwnedSchema()
    {
        using var history = new HistoricalRatesDbContext(Options<HistoricalRatesDbContext>());
        using var positions = new PositionsDbContext(Options<PositionsDbContext>());
        var contexts = new DbContext[] { history, positions }
            .ToDictionary(context => context.GetType().Assembly.GetName().Name!);
        Assert.Equal(ModuleRules.OwnedSchemas.Keys.Order(), contexts.Keys.Order());

        foreach (var (module, schema) in ModuleRules.OwnedSchemas)
        {
            Assert.Empty(ArchitectureGuard.CheckModel(contexts[module].Model, schema));
            var sources = Repository.Modules.Single(project => project.Name == module).SourceFiles.ToArray();
            Assert.NotEmpty(sources);
            Assert.Empty(sources.SelectMany(file =>
                ArchitectureGuard.CheckSql(File.ReadAllText(file), schema).Select(failure => $"{file}: {failure}")));
        }
    }

    [Fact]
    public void ModuleTests_ReferenceOnlyTheProjectTheyTest()
    {
        // Contracts come with the module; a second implementation would make it a test of the host.
        string[] suffixes = [".UnitTests", ".IntegrationTests"];
        var suites = Repository.TestProjects.Where(project => project.Name != "FundingMonitor.ArchitectureTests").ToArray();
        Assert.NotEmpty(suites);
        Assert.All(suites, suite =>
        {
            var suffix = Assert.Single(suffixes, suite.Name.EndsWith);
            var tested = suite.Name[..^suffix.Length];
            string[] expected = tested == ModuleRules.ApiHost
                ? [ModuleRules.ApiHost, ModuleRules.DatabaseMigrator]
                : [tested];
            Assert.Equal(expected, suite.ProjectReferences.Order(StringComparer.Ordinal));
        });
    }

    private static DbContextOptions<TContext> Options<TContext>() where TContext : DbContext =>
        new DbContextOptionsBuilder<TContext>().UseNpgsql("Host=localhost;Database=unused").Options;
}
