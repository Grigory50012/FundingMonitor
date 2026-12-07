namespace FundingMonitor.SharedKernel;

public enum ErrorType
{
    Validation,
    Timeout,
    Unavailable
}

public sealed record Error(string Code, string Description, ErrorType Type);
