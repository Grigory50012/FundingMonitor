namespace FundingMonitor.SharedKernel;

public static class FundingApr
{
    /// <summary>
    /// Annualized funding in percent: the per-payment rate (fraction) times 100,
    /// times the number of payments in a year.
    /// </summary>
    public static decimal Calculate(decimal rate, decimal intervalHours) =>
        rate * 100m * 24m / intervalHours * 365m;
}
