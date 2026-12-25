using System.Xml.Linq;

namespace FundingMonitor.ArchitectureTests;

/// <summary>Projects and sources of the repository, read from disk so that a new project is checked at once.</summary>
internal static class Repository
{
    private static readonly string Root = FindRoot();

    public static IReadOnlyList<Project> ProductionProjects { get; } = Projects("src");
    public static IReadOnlyList<Project> TestProjects { get; } = Projects("tests");

    /// <summary>Module implementations: projects under src/Modules other than contracts.</summary>
    public static IReadOnlyList<Project> Modules { get; } = ProductionProjects
        .Where(project => project.File.StartsWith(Path.Combine(Root, "src", "Modules"), StringComparison.Ordinal) && !project.IsContracts)
        .ToArray();

    private static Project[] Projects(string folder) =>
        Directory.EnumerateFiles(Path.Combine(Root, folder), "*.csproj", SearchOption.AllDirectories)
            .Select(file => new Project(file))
            .OrderBy(project => project.Name, StringComparer.Ordinal)
            .ToArray();

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "FundingMonitor.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("FundingMonitor repository root was not found.");
    }
}

internal sealed class Project(string file)
{
    private readonly XDocument _document = XDocument.Load(file);

    public string File { get; } = file;
    public string Name { get; } = Path.GetFileNameWithoutExtension(file);
    public bool IsContracts => Name.EndsWith(".Contracts", StringComparison.Ordinal);

    /// <summary>The compiled assembly, copied next to the tests through the host and migrator references.</summary>
    public string AssemblyFile => Path.Combine(AppContext.BaseDirectory, Name + ".dll");

    public IEnumerable<string> ProjectReferences => Includes("ProjectReference")
        // MSBuild paths use '\' even on Unix, where Path does not treat it as a separator.
        .Select(include => Path.GetFileNameWithoutExtension(include.Replace('\\', '/')));

    public IEnumerable<string> PackageReferences => Includes("PackageReference");
    public IEnumerable<string> FrameworkReferences => Includes("FrameworkReference");

    public IEnumerable<string> SourceFiles =>
        Directory.EnumerateFiles(Path.GetDirectoryName(File)!, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Split(Path.DirectorySeparatorChar).Any(segment => segment is "bin" or "obj"));

    private IEnumerable<string> Includes(string element) =>
        _document.Descendants(element).Select(node => node.Attribute("Include")?.Value).OfType<string>();
}
