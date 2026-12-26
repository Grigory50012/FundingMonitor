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
        RequireNonNegative(minAprPercent, nameof(minAprPercent), "Minimum APR");
        RequireNonNegative(maxAdversePriceSpreadPercent, nameof(maxAdversePriceSpreadPercent), "Maximum adverse price spread");
        var (selectedExchanges, selectedAssetType) = ParseCommonFilters(exchanges, assetType, minVolume24hUsd);
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var opportunities = await fundingHandler.HandleAsync(
            new GetFundingArbitrageQuery(symbol, selectedExchanges, minAprPercent,
                maxAdversePriceSpreadPercent, sameFundingIntervalOnly, minVolume24hUsd, selectedAssetType),
            HttpContext.RequestAborted);
        return Ok(opportunities);
    }

    /// <summary>
    /// One pair with the given sides, as an open position holds it: the row stays when the prices have
    /// converged or the rates have turned, and its APR spread is negative when the position pays.
    /// shortSymbol and longSymbol pick the legs when an exchange lists the coin under several symbols.
    /// </summary>
    [HttpGet("funding/pair")]
    [ProducesResponseType(typeof(FundingArbitrageDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FundingArbitrageDto>> GetFundingPair(
        [FromQuery] string symbol,
        [FromQuery] string shortExchange,
        [FromQuery] string longExchange,
        [FromQuery] string? shortSymbol = null,
        [FromQuery] string? longSymbol = null)
    {
        if (!Symbol.TryCreate(symbol, out var coin))
            ModelState.AddModelError(nameof(symbol), $"Invalid symbol '{symbol}'. Expected a pair such as BTC-USDT.");
        if (!ExchangeId.TryParse(shortExchange, out var shortId))
            ModelState.AddModelError(nameof(shortExchange), $"Unknown exchange '{shortExchange}'.");
        if (!ExchangeId.TryParse(longExchange, out var longId))
            ModelState.AddModelError(nameof(longExchange), $"Unknown exchange '{longExchange}'.");
        else if (shortId == longId)
            ModelState.AddModelError(nameof(longExchange), "Short and long legs must be on different exchanges.");
        var shortLeg = ParseOptionalSymbol(shortSymbol, nameof(shortSymbol));
        var longLeg = ParseOptionalSymbol(longSymbol, nameof(longSymbol));
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var row = await fundingHandler.HandlePairAsync(
            new GetFundingPairQuery(coin, shortId, longId, shortLeg, longLeg), HttpContext.RequestAborted);
        return row is null ? NotFound() : Ok(row);
    }

    private Symbol? ParseOptionalSymbol(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        if (Symbol.TryCreate(value, out var symbol))
            return symbol;
        ModelState.AddModelError(name, $"Invalid symbol '{value}'.");
        return null;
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
        RequireNonNegative(minPriceSpreadPercent, nameof(minPriceSpreadPercent), "Minimum price spread");
        RequireNonNegative(maxAdverseAprPercent, nameof(maxAdverseAprPercent), "Maximum adverse APR");
        var (selectedExchanges, selectedAssetType) = ParseCommonFilters(exchanges, assetType, minVolume24hUsd);
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var query = new GetFuturesArbitrageQuery(symbol, selectedExchanges,
            minPriceSpreadPercent, maxAdverseAprPercent, minVolume24hUsd, selectedAssetType);
        return Ok(await futuresHandler.HandleAsync(query, HttpContext.RequestAborted));
    }

    /// <summary>Filters both tables share; what is wrong with them goes to ModelState.</summary>
    private (IReadOnlyCollection<ExchangeId>? Exchanges, AssetType? AssetType) ParseCommonFilters(
        string? exchanges, string? assetType, decimal? minVolume24hUsd)
    {
        if (!AssetTypes.TryParse(assetType, out var selectedAssetType))
            ModelState.AddModelError(nameof(assetType), "Asset type must be crypto, stock, commodity or other.");
        if (!ExchangeId.TryParseList(exchanges, out var selectedExchanges, out var exchangesError))
            ModelState.AddModelError(nameof(exchanges), exchangesError!);
        RequireNonNegative(minVolume24hUsd, nameof(minVolume24hUsd), "Minimum 24h volume");
        return (selectedExchanges, selectedAssetType);
    }

    private void RequireNonNegative(decimal? value, string name, string description)
    {
        if (value < 0)
            ModelState.AddModelError(name, $"{description} must be non-negative.");
    }
}
