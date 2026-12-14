using FundingMonitor.SharedKernel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace FundingMonitor.CurrentMarketData.GetOrderBook;

[ApiController]
[Route("api/v1/[controller]")]
[Produces("application/json")]
public sealed class OrderBookController : ControllerBase
{
    /// <summary>Order book of one exchange symbol, read from the exchange on request (cached for a second).</summary>
    [HttpGet]
    [ProducesResponseType(typeof(OrderBookDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    public async Task<ActionResult<OrderBookDto>> GetOrderBook(
        [FromServices] OrderBookCache cache,
        [FromQuery] string exchange,
        [FromQuery] string symbol)
    {
        if (!ExchangeId.TryParse(exchange, out var exchangeId))
            ModelState.AddModelError(nameof(exchange), $"Unsupported exchange '{exchange}'.");
        if (!Symbol.TryCreate(symbol, out var requestedSymbol))
            ModelState.AddModelError(nameof(symbol), $"Invalid symbol '{symbol}'. Expected a pair such as BTC-USDT.");
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var result = await cache.GetAsync(exchangeId, requestedSymbol, HttpContext.RequestAborted);
        if (!result.IsSuccess)
            return Problem(result.Error!.Description, statusCode: StatusCodes.Status502BadGateway, title: result.Error.Code);

        var book = result.Value!;
        return Ok(new OrderBookDto(
            book.Exchange.Value,
            book.Symbol.Value,
            book.Bids.Select(level => new OrderBookLevelDto(level.Price, level.Quantity)).ToList(),
            book.Asks.Select(level => new OrderBookLevelDto(level.Price, level.Quantity)).ToList(),
            book.ObservedOnUtc.UtcDateTime));
    }
}
