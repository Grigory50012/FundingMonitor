namespace FundingMonitor.ApiHost.IntegrationTests.Infrastructure;

internal static class RepositoryFiles
{
    /// <summary>A production file under src, such as the NLog configuration the host really uses.</summary>
    public static string Source(string relativePath)
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "FundingMonitor.sln")))
            root = Directory.GetParent(root)!.FullName;
        return Path.Combine(root, "src", relativePath);
    }
}
