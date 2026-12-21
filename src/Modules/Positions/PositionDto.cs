namespace FundingMonitor.Positions;

/// <summary>
/// An arbitrage position entered by the user. Symbol is the coin under its common name (PEPE-USDT);
/// ShortSymbol and LongSymbol are the exchange symbols (1000PEPE-USDT). Quantities and entry prices are
/// in the units of the exchange symbol, as the exchange shows them. ClosedAtUtc is null while open.
/// </summary>
public sealed record PositionDto(
    Guid Id,
    string Symbol,
    string ShortExchange,
    string ShortSymbol,
    string LongExchange,
    string LongSymbol,
    decimal ShortQuantity,
    decimal LongQuantity,
    decimal ShortEntryPrice,
    decimal LongEntryPrice,
    DateTimeOffset OpenedAtUtc,
    DateTimeOffset? ClosedAtUtc,
    string? Note);

/// <summary>
/// A new position or new values of one. OpenedAtUtc defaults to the time of saving a new position.
/// </summary>
public sealed record SavePositionRequest(
    string Symbol,
    string ShortExchange,
    string ShortSymbol,
    string LongExchange,
    string LongSymbol,
    decimal ShortQuantity,
    decimal LongQuantity,
    decimal ShortEntryPrice,
    decimal LongEntryPrice,
    DateTimeOffset? OpenedAtUtc = null,
    string? Note = null);
