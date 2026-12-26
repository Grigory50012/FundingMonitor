using FundingMonitor.SharedKernel;

namespace FundingMonitor.ExchangeIntegration.Contracts;

/// <summary>
/// One answer of an exchange. TradingSymbols are the contracts its instrument list says are traded, null when the
/// list is unknown. A contract missing from both has stopped: its last price is frozen and must not be shown.
/// </summary>
public sealed record CurrentRates(
    IReadOnlyList<CurrentRateSnapshot> Rates,
    IReadOnlySet<Symbol>? TradingSymbols = null);
