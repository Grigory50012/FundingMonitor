using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.SharedKernel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace FundingMonitor.CurrentMarketData.GetCurrentMarketData;

[ApiController]
[Route("api/v1/[controller]")]
[Produces("application/json")]
public sealed class FundingRatesController(
    ICurrentMarketDataModule currentMarketData,
    ILogger<FundingRatesController> logger) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(List<FundingRateDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<List<FundingRateDto>>> GetFundingRates(
        [FromQuery] string? symbol,
        [FromQuery] string? exchanges)
    {
        if (!ExchangeId.TryParseList(exchanges, out var selectedExchanges, out var exchangesError))
        {
            ModelState.AddModelError(nameof(exchanges), exchangesError!);
            return ValidationProblem(ModelState);
        }

        var rates = await currentMarketData.GetCurrentMarketDataAsync(
            new CurrentMarketDataQuery(symbol, selectedExchanges),
            HttpContext.RequestAborted);
        logger.LogDebug("Current rates selected: {Count}", rates.Count);
        return Ok(rates.Select(ToDto).ToList());
    }

    private static FundingRateDto ToDto(CurrentMarketDataView rate) => new(
        rate.Exchange.Value,
        rate.Symbol.Value,
        rate.MarkPrice,
        rate.FundingRate ?? 0m,
        rate.Apr,
        rate.FundingIntervalHours is > 0 ? 24 / rate.FundingIntervalHours.Value : 3,
        rate.NextFundingTime?.UtcDateTime,
        ExchangeCatalog.GetTradeUrl(rate.Exchange, rate.Symbol));
}
