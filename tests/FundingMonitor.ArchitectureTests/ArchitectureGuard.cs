using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace FundingMonitor.ArchitectureTests;

internal static class ArchitectureGuard
{
    // The host surface is deliberately closed. New types require review.
    private static readonly HashSet<string> HostTypes =
    [
        // Host-only logging configuration and request diagnostics; no business dependencies.
        "FundingMonitor.Hosting.LocalLogging",
        "FundingMonitor.ApiHost.Shared.Middleware.RequestLoggingMiddleware",
        "Program", "FundingMonitor.ApiHost.Shared.Middleware.ExceptionHandlingMiddleware",
        "FundingMonitor.ApiHost.Shared.Health.HealthResponseWriter"
    ];

    // current_rates was dropped (ADR 0015); no query may bring it back.
    private static readonly string[] KnownSchemas = [.. ModuleRules.OwnedSchemas.Values, "current_rates"];

    public static IReadOnlyList<string> CheckAssembly(byte[] assembly)
    {
        using var stream = new MemoryStream(assembly);
        using var pe = new PEReader(stream);
        var metadata = pe.GetMetadataReader();
        var owner = metadata.GetString(metadata.GetAssemblyDefinition().Name);
        var failures = new List<string>();
        foreach (var handle in metadata.AssemblyReferences)
        {
            var target = metadata.GetString(metadata.GetAssemblyReference(handle).Name);
            var violation = ReferenceViolation(owner, target);
            if (violation is not null) failures.Add($"{owner} -> {target}: {violation}");
        }
        foreach (var handle in metadata.TypeDefinitions)
        {
            var type = metadata.GetTypeDefinition(handle);
            var name = metadata.GetString(type.Name);
            if (name.StartsWith('<')) continue; // Compiler-generated closures and async state machines.
            var fullName = FullName(metadata, handle);
            if (owner == ModuleRules.ApiHost && !HostTypes.Contains(fullName))
                failures.Add($"{fullName}: host surface contains business or unreviewed types");
        }
        return failures;
    }

    private static string FullName(MetadataReader metadata, TypeDefinitionHandle handle)
    {
        var type = metadata.GetTypeDefinition(handle);
        var name = metadata.GetString(type.Name);
        if (!type.GetDeclaringType().IsNil) return $"{FullName(metadata, type.GetDeclaringType())}+{name}";
        var ns = metadata.GetString(type.Namespace);
        return string.IsNullOrEmpty(ns) ? name : $"{ns}.{name}";
    }

    private static string? ReferenceViolation(string owner, string target)
    {
        if (target.StartsWith("FundingMonitor.", StringComparison.Ordinal))
            return ModuleRules.AllowedReferences.TryGetValue(owner, out var allowed) && allowed.Contains(target)
                ? null : "dependency outside the approved matrix";
        if (!owner.EndsWith(".Contracts", StringComparison.Ordinal) && owner != ModuleRules.SharedKernel)
            return null;
        return target is "netstandard" or "mscorlib" or "System" || target.StartsWith("System.", StringComparison.Ordinal)
            ? null : "framework or external dependency in contracts/kernel";
    }

    public static IReadOnlyList<string> CheckSql(string source, string ownedSchema)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        // Parse C# literals, not comments or using directives; handles raw and interpolated SQL as well.
        var strings = root.DescendantNodes().OfType<LiteralExpressionSyntax>()
            .Where(node => node.IsKind(SyntaxKind.StringLiteralExpression)).Select(node => node.Token.ValueText)
            .Concat(root.DescendantNodes().OfType<InterpolatedStringExpressionSyntax>().Select(node =>
                string.Concat(node.Contents.OfType<InterpolatedStringTextSyntax>().Select(text => text.TextToken.ValueText))));
        var failures = new List<string>();
        foreach (var sql in strings)
        {
            if (Regex.IsMatch(sql, @"\bsearch_path\b", RegexOptions.IgnoreCase))
                failures.Add("Repositories must not change search_path");
            foreach (Match match in Regex.Matches(sql,
                         "\\b(?:FROM|JOIN|INTO|UPDATE|TABLE)\\s+(?:\"(?<schema>[^\"]+)\"|(?<schema>\\w+))\\s*\\.", RegexOptions.IgnoreCase))
                if (!string.Equals(match.Groups["schema"].Value, ownedSchema, StringComparison.Ordinal))
                    failures.Add($"SQL accesses foreign schema {match.Groups["schema"].Value}");
            foreach (var knownSchema in KnownSchemas)
                if (knownSchema != ownedSchema && Regex.IsMatch(sql, $@"\b{knownSchema}\b"))
                    failures.Add($"Literal references foreign schema {knownSchema}");
        }
        return failures;
    }

    public static IReadOnlyList<string> CheckModel(IReadOnlyModel model, string ownedSchema)
    {
        var failures = new List<string>();
        foreach (var entity in model.GetEntityTypes())
        {
            if (entity.GetTableName() is not null && entity.GetSchema() != ownedSchema)
                failures.Add($"{entity.Name}: table schema {entity.GetSchema()} is not {ownedSchema}");
            if (entity.GetViewName() is not null && entity.GetViewSchema() != ownedSchema)
                failures.Add($"{entity.Name}: foreign view schema");
            if (entity.GetSqlQuery() is not null)
                failures.Add($"{entity.Name}: SQL query model mappings require explicit boundary review");
        }
        foreach (var sequence in model.GetSequences())
            if (sequence.Schema != ownedSchema) failures.Add($"{sequence.Name}: foreign sequence schema");
        return failures;
    }
}
