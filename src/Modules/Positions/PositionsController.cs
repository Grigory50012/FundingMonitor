using FundingMonitor.Positions.Persistence;
using FundingMonitor.SharedKernel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FundingMonitor.Positions;

/// <summary>Arbitrage positions entered by the user (ADR 0018).</summary>
[ApiController]
[Route("api/v1/Positions")]
[Produces("application/json")]
public sealed class PositionsController : ControllerBase
{
    private const int MaxNoteLength = 500;
    private readonly PositionsRepository _repository;
    private readonly TimeProvider _timeProvider;

    public PositionsController(IDbContextFactory<PositionsDbContext> contexts, TimeProvider timeProvider)
    {
        _repository = new PositionsRepository(contexts);
        _timeProvider = timeProvider;
    }

    /// <summary>Open positions, newest first; with status=closed, closed ones, last closed first.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(List<PositionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<List<PositionDto>>> GetPositions([FromQuery] string? status = null)
    {
        var closed = status?.Trim().ToLowerInvariant() switch
        {
            null or "" or "open" => false,
            "closed" => true,
            _ => (bool?)null
        };
        if (closed is null)
        {
            ModelState.AddModelError(nameof(status), "Status must be open or closed.");
            return ValidationProblem(ModelState);
        }

        var positions = await _repository.ListAsync(closed.Value, HttpContext.RequestAborted);
        return Ok(positions.Select(ToDto).ToList());
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(PositionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PositionDto>> GetPosition(Guid id)
    {
        var position = await _repository.FindAsync(id, HttpContext.RequestAborted);
        return position is null ? NotFound() : Ok(ToDto(position));
    }

    [HttpPost]
    [ProducesResponseType(typeof(PositionDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PositionDto>> CreatePosition([FromBody] SavePositionRequest request)
    {
        var values = Validate(request);
        if (values is null)
            return ValidationProblem(ModelState);

        var position = new PositionDb
        {
            Id = Guid.CreateVersion7(),
            OpenedAtUtc = (request.OpenedAtUtc ?? _timeProvider.GetUtcNow()).ToUniversalTime()
        };
        values(position);
        await _repository.AddAsync(position, HttpContext.RequestAborted);
        return CreatedAtAction(nameof(GetPosition), new { id = position.Id }, ToDto(position));
    }

    /// <summary>New sizes, entry prices or legs, after adding to the position or closing part of it.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(PositionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PositionDto>> UpdatePosition(Guid id, [FromBody] SavePositionRequest request)
    {
        var values = Validate(request);
        if (values is null)
            return ValidationProblem(ModelState);

        var position = await _repository.UpdateAsync(id, stored =>
        {
            values(stored);
            if (request.OpenedAtUtc is { } openedAt)
                stored.OpenedAtUtc = openedAt.ToUniversalTime();
        }, HttpContext.RequestAborted);
        return position is null ? NotFound() : Ok(ToDto(position));
    }

    /// <summary>Marks the position closed now. It stays stored for the journal.</summary>
    [HttpPost("{id:guid}/close")]
    [ProducesResponseType(typeof(PositionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PositionDto>> ClosePosition(Guid id)
    {
        var now = _timeProvider.GetUtcNow();
        var position = await _repository.UpdateAsync(id, stored => stored.ClosedAtUtc ??= now, HttpContext.RequestAborted);
        return position is null ? NotFound() : Ok(ToDto(position));
    }

    /// <summary>Removes a position entered by mistake. A finished trade is closed, not deleted.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeletePosition(Guid id) =>
        await _repository.DeleteAsync(id, HttpContext.RequestAborted) ? NoContent() : NotFound();

    /// <summary>Checks the request and returns how to apply it, or null with the errors in ModelState.</summary>
    private Action<PositionDb>? Validate(SavePositionRequest request)
    {
        if (!Symbol.TryCreate(request.Symbol, out var coin))
            ModelState.AddModelError(nameof(request.Symbol), $"Invalid symbol '{request.Symbol}'. Expected a pair such as BTC-USDT.");
        if (!ExchangeId.TryParse(request.ShortExchange, out var shortExchange))
            ModelState.AddModelError(nameof(request.ShortExchange), $"Unknown exchange '{request.ShortExchange}'.");
        if (!ExchangeId.TryParse(request.LongExchange, out var longExchange))
            ModelState.AddModelError(nameof(request.LongExchange), $"Unknown exchange '{request.LongExchange}'.");
        else if (shortExchange == longExchange)
            ModelState.AddModelError(nameof(request.LongExchange), "Short and long legs must be on different exchanges.");
        if (!Symbol.TryCreate(request.ShortSymbol, out var shortSymbol))
            ModelState.AddModelError(nameof(request.ShortSymbol), $"Invalid symbol '{request.ShortSymbol}'.");
        if (!Symbol.TryCreate(request.LongSymbol, out var longSymbol))
            ModelState.AddModelError(nameof(request.LongSymbol), $"Invalid symbol '{request.LongSymbol}'.");
        RequirePositive(request.ShortQuantity, nameof(request.ShortQuantity));
        RequirePositive(request.LongQuantity, nameof(request.LongQuantity));
        RequirePositive(request.ShortEntryPrice, nameof(request.ShortEntryPrice));
        RequirePositive(request.LongEntryPrice, nameof(request.LongEntryPrice));
        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        if (note?.Length > MaxNoteLength)
            ModelState.AddModelError(nameof(request.Note), $"Note must be at most {MaxNoteLength} characters.");
        if (!ModelState.IsValid)
            return null;

        return position =>
        {
            position.Symbol = coin.Value;
            position.ShortExchange = shortExchange.Value;
            position.ShortSymbol = shortSymbol.Value;
            position.LongExchange = longExchange.Value;
            position.LongSymbol = longSymbol.Value;
            position.ShortQuantity = request.ShortQuantity;
            position.LongQuantity = request.LongQuantity;
            position.ShortEntryPrice = request.ShortEntryPrice;
            position.LongEntryPrice = request.LongEntryPrice;
            position.Note = note;
        };
    }

    private void RequirePositive(decimal value, string name)
    {
        if (value <= 0m)
            ModelState.AddModelError(name, "Must be positive.");
    }

    private static PositionDto ToDto(PositionDb position) => new(
        position.Id,
        position.Symbol,
        position.ShortExchange,
        position.ShortSymbol,
        position.LongExchange,
        position.LongSymbol,
        position.ShortQuantity,
        position.LongQuantity,
        position.ShortEntryPrice,
        position.LongEntryPrice,
        position.OpenedAtUtc,
        position.ClosedAtUtc,
        position.Note);
}
