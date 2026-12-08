using FundingMonitor.SharedKernel;

namespace FundingMonitor.HistoricalRates.Persistence;

/// <summary>
/// Funding payments with a funding time in [From, Until]; an omitted bound leaves that side open.
/// Without a symbol or exchanges, payments of every contract.
/// </summary>
public sealed record PaymentsQuery(
    DateTimeOffset? From = null,
    DateTimeOffset? Until = null,
    Symbol? Symbol = null,
    IReadOnlyCollection<ExchangeId>? Exchanges = null);
