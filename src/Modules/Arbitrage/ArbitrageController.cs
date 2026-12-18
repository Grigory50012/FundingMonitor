using FundingMonitor.Arbitrage.GetArbitrageCoins;
using FundingMonitor.Arbitrage.GetFundingArbitrage;
using FundingMonitor.Arbitrage.GetFuturesArbitrage;
using FundingMonitor.SharedKernel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace FundingMonitor.Arbitrage;

[ApiController]
[Route("api/v1/Arbitrage")]
[Produces("application/json")]
public sealed class ArbitrageController(GetFundingArbitrageHandler fundingHandler, GetFuturesArbitrageHandler futuresHandler) : ControllerBase
{
    private const string AssetTypeError = "Asset type must be crypto, stock, commodity or other.";

    [HttpGet("funding")]
    [ProducesResponseType(typeof(List<FundingArbitrageDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<FundingArbitrageDto>>> GetFundingArbitrage(
        [FromQuery] string? symbol = null,
        [FromQuery] string? exchanges = null,
        [FromQuery] decimal? minAprPercent = null,
        [FromQuery] decimal? maxAdversePriceSpreadPercent = null,
        [FromQuery] bool sameFundingIntervalOnly = false,
        [FromQuery] decimal? minVolume24hUsd = null,
        [FromQuery] string? assetType = null)
    {
        if (!AssetTypes.TryParse(assetType, out var selectedAssetType))
            ModelState.AddModelError(nameof(assetType), AssetTypeError);
        if (minAprPercent < 0)
            ModelState.AddModelError(nameof(minAprPercent), "Minimum APR must be non-negative.");
        if (maxAdversePriceSpreadPercent < 0)
            ModelState.AddModelError(nameof(maxAdversePriceSpreadPercent), "Maximum adverse price spread must be non-negative.");
        if (minVolume24hUsd < 0)
            ModelState.AddModelError(nameof(minVolume24hUsd), "Minimum 24h volume must be non-negative.");
        if (!ExchangeId.TryParseList(exchanges, out var selectedExchanges, out var exchangesError))
            ModelState.AddModelError(nameof(exchanges), exchangesError!);
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var opportunities = await fundingHandler.HandleAsync(
            new GetFundingArbitrageQuery(symbol, selectedExchanges, minAprPercent,
                maxAdversePriceSpreadPercent, sameFundingIntervalOnly, minVolume24hUsd, selectedAssetType),
            HttpContext.RequestAborted);
        return Ok(opportunities);
    }

    /// <summary>Coins that form at least one pair, under their common names (PEPE-USDT).</summary>
    [HttpGet("coins")]
    [ProducesResponseType(typeof(List<string>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<string>>> GetCoins([FromServices] GetArbitrageCoinsHandler coinsHandler) =>
        Ok(await coinsHandler.HandleAsync(HttpContext.RequestAborted));

    [HttpGet("futures")]
    [ProducesResponseType(typeof(List<FuturesArbitrageDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<FuturesArbitrageDto>>> GetFuturesArbitrage(
        [FromQuery] string? symbol = null,
        [FromQuery] string? exchanges = null,
        [FromQuery] decimal? minPriceSpreadPercent = null,
        [FromQuery] decimal? maxAdverseAprPercent = null,
        [FromQuery] decimal? minVolume24hUsd = null,
        [FromQuery] string? assetType = null)
    {
        if (!AssetTypes.TryParse(assetType, out var selectedAssetType))
            ModelState.AddModelError(nameof(assetType), AssetTypeError);
        if (minPriceSpreadPercent < 0)
            ModelState.AddModelError(nameof(minPriceSpreadPercent), "Minimum price spread must be non-negative.");
        if (maxAdverseAprPercent < 0)
            ModelState.AddModelError(nameof(maxAdverseAprPercent), "Maximum adverse APR must be non-negative.");
        if (minVolume24hUsd < 0)
            ModelState.AddModelError(nameof(minVolume24hUsd), "Minimum 24h volume must be non-negative.");
        if (!ExchangeId.TryParseList(exchanges, out var selectedExchanges, out var exchangesError))
            ModelState.AddModelError(nameof(exchanges), exchangesError!);
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var query = new GetFuturesArbitrageQuery(symbol, selectedExchanges,
            minPriceSpreadPercent, maxAdverseAprPercent, minVolume24hUsd, selectedAssetType);
        return Ok(await futuresHandler.HandleAsync(query, HttpContext.RequestAborted));
    }
}
