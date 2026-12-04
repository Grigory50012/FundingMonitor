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
        [FromQuery] bool sameFundingIntervalOnly = false)
    {
        if (minAprPercent < 0)
            ModelState.AddModelError(nameof(minAprPercent), "Minimum APR must be non-negative.");
        if (maxAdversePriceSpreadPercent < 0)
            ModelState.AddModelError(nameof(maxAdversePriceSpreadPercent), "Maximum adverse price spread must be non-negative.");
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var opportunities = await fundingHandler.HandleAsync(
            new GetFundingArbitrageQuery(symbol, ExchangeId.ParseList(exchanges), minAprPercent,
                maxAdversePriceSpreadPercent, sameFundingIntervalOnly),
            HttpContext.RequestAborted);
        return Ok(opportunities);
    }

    [HttpGet("futures")]
    [ProducesResponseType(typeof(List<FuturesArbitrageDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<FuturesArbitrageDto>>> GetFuturesArbitrage(
        [FromQuery] string? symbol = null,
        [FromQuery] string? exchanges = null,
        [FromQuery] decimal? minPriceSpreadPercent = null,
        [FromQuery] decimal? maxAdverseAprPercent = null)
    {
        if (minPriceSpreadPercent < 0)
            ModelState.AddModelError(nameof(minPriceSpreadPercent), "Minimum price spread must be non-negative.");
        if (maxAdverseAprPercent < 0)
            ModelState.AddModelError(nameof(maxAdverseAprPercent), "Maximum adverse APR must be non-negative.");
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var query = new GetFuturesArbitrageQuery(symbol, ExchangeId.ParseList(exchanges),
            minPriceSpreadPercent, maxAdverseAprPercent);
        return Ok(await futuresHandler.HandleAsync(query, HttpContext.RequestAborted));
    }
}
