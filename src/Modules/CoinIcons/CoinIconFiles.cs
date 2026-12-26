namespace FundingMonitor.CoinIcons;

/// <summary>The cache folder: the saved CoinMarketCap map and the icons by asset id.</summary>
internal sealed class CoinIconFiles(string directory, TimeProvider time)
{
    /// <summary>Versioned: v2 adds untracked assets, so a map saved without them is not reused.</summary>
    public string MapPath { get; } = Path.Combine(directory, "coinmarketcap-map-v2.json");

    public string IconPath(int id) => Path.Combine(directory, $"{id}.png");

    /// <summary>Readers see the old file or the whole new one, never a part of it.</summary>
    public async Task WriteAsync(string path, byte[] content)
    {
        Directory.CreateDirectory(directory);
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        await File.WriteAllBytesAsync(temporary, content);
        File.Move(temporary, path, overwrite: true);
        File.SetLastWriteTimeUtc(path, time.GetUtcNow().UtcDateTime);
    }
}
