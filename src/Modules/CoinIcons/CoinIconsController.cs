using System.Text.RegularExpressions;
using FundingMonitor.SharedKernel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace FundingMonitor.CoinIcons;

/// <summary>Coin icons for the tables, from CoinMarketCap through a disk cache.</summary>
[ApiController]
[Route("api/v1/Coins")]
public sealed partial class CoinIconsController(CoinIconStore store) : ControllerBase
{
    /// <summary>
    /// The browser keeps an icon a day without asking the API; a day, not longer, so a corrected icon (a manual
    /// match in CoinIconResolver) reaches the table soon.
    /// </summary>
    private const string IconCacheControl = "public, max-age=86400";
    /// <summary>
    /// A missing icon is not cached by the browser: a fix on the server shows on the next page load. The page itself
    /// asks once per coin, and the API answers it from memory.
    /// </summary>
    private const string MissingCacheControl = "no-store";

    /// <summary>
    /// The coin's 64×64 PNG icon; 404 when CoinMarketCap has none. assetType is the pair's type (crypto by
    /// default): a TradFi ticker gets its stock or commodity icon, not a coin's with the same ticker.
    /// </summary>
    [HttpGet("{coin}/icon")]
    [ProducesResponseType(typeof(FileResult), StatusCodes.Status200OK, "image/png")]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetIcon(string coin, [FromQuery] string? assetType = null)
    {
        if (!CoinPattern().IsMatch(coin))
            ModelState.AddModelError(nameof(coin), "Coin must be 1–30 letters or digits, like BTC.");
        if (!AssetTypes.TryParse(assetType, out var type))
            ModelState.AddModelError(nameof(assetType), "Asset type must be crypto, stock, commodity or other.");
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var path = await store.GetIconPathAsync(coin.ToUpperInvariant(), type ?? AssetType.Crypto, HttpContext.RequestAborted);
        if (path is null)
        {
            Response.Headers.CacheControl = MissingCacheControl;
            // A coin without an icon is a normal answer, repeated on every page load: not a warning in the log.
            HttpContext.Items[RequestLogging.ExpectedClientErrorItem] = true;
            return NotFound();
        }

        Response.Headers.CacheControl = IconCacheControl;
        return PhysicalFile(path, "image/png");
    }

    [GeneratedRegex("^[A-Za-z0-9]{1,30}$")]
    private static partial Regex CoinPattern();
}
