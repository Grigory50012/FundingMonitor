namespace FundingMonitor.HistoricalRates.Persistence;

/// <summary>
/// Grows whenever stored payments change, so a reader that keeps them in memory knows when to read them
/// again. It lives in memory: one process collects the history (ADR 0014).
/// </summary>
internal sealed class HistoryVersion
{
    private long _value;

    public long Current => Interlocked.Read(ref _value);

    public void Advance() => Interlocked.Increment(ref _value);
}
