namespace FundingMonitor.SharedKernel;

/// <summary>Agreements between module endpoints and the host's request log.</summary>
public static class RequestLogging
{
    /// <summary>
    /// HttpContext.Items key an endpoint sets when its 4xx answer is a normal outcome, not a client mistake: the host
    /// then logs the request as Information instead of Warning. Example: a coin without an icon answers 404 on every
    /// page load.
    /// </summary>
    public const string ExpectedClientErrorItem = "FundingMonitor.ExpectedClientError";
}
