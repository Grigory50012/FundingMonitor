using FundingMonitor.HistoricalRates.Persistence;
using FundingMonitor.SharedKernel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace FundingMonitor.HistoricalRates.GetHistory;

[ApiController]
[Route("api/v1/[controller]")]
public sealed class HistoryController : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(List<HistoricalFundingRateDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<List<HistoricalFundingRateDto>>> GetHistory(
        [FromServices] IHistoricalRatesRepository repository,
        [FromQuery] string symbol,
        [FromQuery] string? exchanges,
        [FromQuery] DateTime? from)
    {
        if (!Symbol.TryCreate(symbol, out var requestedSymbol))
            ModelState.AddModelError(nameof(symbol), $"Invalid symbol '{symbol}'. Expected a pair such as BTC-USDT.");
        if (!ExchangeId.TryParseList(exchanges, out var selectedExchanges, out var exchangesError))
            ModelState.AddModelError(nameof(exchanges), exchangesError!);
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var query = new PaymentsQuery(ToUtcOffset(from), Symbol: requestedSymbol, Exchanges: selectedExchanges);
        var payments = await repository.GetPaymentsAsync(query, HttpContext.RequestAborted);
        return Ok(payments.OrderByDescending(rate => rate.FundingTime).Select(rate => new HistoricalFundingRateDto(
            rate.Exchange.Value, rate.Symbol.Value, rate.FundingRate, rate.FundingTime.UtcDateTime, rate.IsSpecial)).ToList());
    }

    private static DateTimeOffset? ToUtcOffset(DateTime? value) => value is null
        ? null
        : new DateTimeOffset(DateTime.SpecifyKind(value.Value, DateTimeKind.Utc));
}
