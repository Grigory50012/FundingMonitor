namespace FundingMonitor.SharedKernel;

/// <summary>A failure as a stable code (for example <c>Exchange.RateLimited</c>) and a short description.</summary>
public sealed record Error(string Code, string Description);
