using System.Text.Json;

namespace FundingMonitor.CoinIcons.CoinMarketCap;

/// <summary>
/// The public CoinMarketCap endpoints the website itself uses: the asset map (ticker → id) and the asset images.
/// Neither needs an API key. Checked 2026-12-24: one map request returns all 7650 active assets (limit up to
/// 9999); untracked assets take four pages (about 30 000); images are 64×64 PNG at s2.coinmarketcap.com.
/// </summary>
internal sealed class CoinMarketCapClient(HttpClient http)
{
    internal const string HttpClientName = "CoinMarketCap";
    internal const string MapUrl = "https://api.coinmarketcap.com/data-api/v3/map/all";
    internal const string ImageUrl = "https://s2.coinmarketcap.com/static/img/coins/64x64/";
    private const int PageSize = 9999;

    /// <summary>All assets with one listing status (active or untracked); throws when CoinMarketCap fails.</summary>
    public async Task<IReadOnlyList<CoinMarketCapListing>> GetListingsAsync(bool untracked, CancellationToken cancellationToken)
    {
        var listings = new List<CoinMarketCapListing>();
        var status = untracked ? "untracked" : "active";
        for (var start = 1; ; start += PageSize)
        {
            await using var stream = await http.GetStreamAsync(
                $"{MapUrl}?listing_status={status}&start={start}&limit={PageSize}", cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var page = ReadPage(document.RootElement, untracked);
            listings.AddRange(page);
            if (page.Count < PageSize)
                return listings;
        }
    }

    /// <summary>The asset image, or null when CoinMarketCap has none (404 or 403).</summary>
    public async Task<byte[]?> GetImageAsync(int id, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync($"{ImageUrl}{id}.png", cancellationToken);
        if (response.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.Forbidden)
            return null;
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentType?.MediaType != "image/png")
            return null;
        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }

    internal static List<CoinMarketCapListing> ReadPage(JsonElement root, bool untracked = false)
    {
        if (!root.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("cryptoCurrencyMap", out var map) || map.ValueKind != JsonValueKind.Array)
        {
            var error = root.TryGetProperty("status", out var status) && status.TryGetProperty("error_message", out var message)
                ? message.GetString()
                : null;
            throw new InvalidDataException($"Unexpected CoinMarketCap map response: {error ?? "no data.cryptoCurrencyMap"}");
        }

        var page = new List<CoinMarketCapListing>(map.GetArrayLength());
        foreach (var item in map.EnumerateArray())
        {
            if (item.TryGetProperty("id", out var id) && id.TryGetInt32(out var idValue) &&
                item.TryGetProperty("symbol", out var symbol) && symbol.GetString() is { Length: > 0 } symbolValue)
            {
                var name = item.TryGetProperty("name", out var nameElement) ? nameElement.GetString() ?? "" : "";
                int? rank = item.TryGetProperty("rank", out var rankElement) && rankElement.TryGetInt32(out var rankValue)
                    ? rankValue
                    : null;
                page.Add(new CoinMarketCapListing(idValue, symbolValue, name, rank, untracked));
            }
        }

        return page;
    }
}
