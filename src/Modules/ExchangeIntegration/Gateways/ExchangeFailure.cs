using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using SdkErrorType = CryptoExchange.Net.Objects.Errors.ErrorType;

namespace FundingMonitor.ExchangeIntegration.Gateways;

/// <summary>A failed answer of the exchange SDK, thrown by <c>EnsureSuccess</c>.</summary>
internal sealed class ExchangeGatewayFailureException(
    string message,
    string? upstreamCode,
    Exception? innerException)
    : Exception(message, innerException)
{
    internal string? UpstreamCode { get; } = upstreamCode;
    internal HttpStatusCode? StatusCode { get; init; }
    internal SdkErrorType? SourceErrorType { get; init; }
}

/// <summary>
/// What went wrong in an exchange request: a stable code for callers and a short reason for the log,
/// without the response body. Unexpected means that neither the exchange nor the network reported the
/// failure, so it is probably a mistake in our code and the log needs the stack trace.
/// </summary>
internal sealed record ExchangeFailure(string Code, HttpStatusCode? StatusCode, string Reason, bool Unexpected)
{
    private const int MaxReasonLength = 400;

    public static ExchangeFailure From(Exception exception, Func<string?, bool> isRateLimitCode)
    {
        var chain = Chain(exception).ToArray();
        var upstream = chain.OfType<ExchangeGatewayFailureException>().FirstOrDefault();
        var statusCode = upstream?.StatusCode ?? chain.OfType<HttpRequestException>()
            .Select(item => item.StatusCode)
            .FirstOrDefault(item => item.HasValue);
        var code = Classify(chain, upstream, statusCode, isRateLimitCode);
        var unexpected = !chain.Any(item => item is ExchangeGatewayFailureException or HttpRequestException
            or SocketException or TimeoutException or OperationCanceledException or JsonException);
        return new(code, statusCode, Describe(code, upstream?.Message ?? exception.Message, chain[^1]), unexpected);
    }

    /// <summary>Whether a response or message says that access is blocked for the country.</summary>
    public static bool IsGeoBlock(string text) => Contains(
        text,
        "restricted location",
        "block access from your country",
        "blocked access from your country",
        "country is restricted",
        "geographical restriction");

    private static string Classify(
        Exception[] chain,
        ExchangeGatewayFailureException? upstream,
        HttpStatusCode? statusCode,
        Func<string?, bool> isRateLimitCode)
    {
        var sdkType = upstream?.SourceErrorType;
        var text = string.Join(
            " ",
            chain.Select(item => $"{(item as ExchangeGatewayFailureException)?.UpstreamCode} {item.Message}"));

        if (chain.Any(item => item is TimeoutException or TaskCanceledException))
            return "Exchange.Timeout";
        if (statusCode == HttpStatusCode.TooManyRequests ||
            isRateLimitCode(upstream?.UpstreamCode) ||
            sdkType is SdkErrorType.RateLimitRequest or SdkErrorType.RateLimitConnection
                or SdkErrorType.RateLimitSubscription or SdkErrorType.RateLimitOrder ||
            Contains(text, "rate limit", "ratelimit", "too many", "access too frequent"))
            return "Exchange.RateLimited";
        if (IsGeoBlock(text))
            return "Exchange.GeoRestricted";
        if (statusCode == HttpStatusCode.Forbidden)
            return "Exchange.AccessDenied";
        if (statusCode == HttpStatusCode.Unauthorized || Contains(text, "authentication", "unauthorized"))
            return "Exchange.Authentication";
        // Bybit and OKX answer an unknown symbol with HTTP 200, so only the SDK type tells about it.
        if (statusCode == HttpStatusCode.BadRequest ||
            sdkType is SdkErrorType.InvalidParameter or SdkErrorType.MissingParameter
                or SdkErrorType.UnknownSymbol or SdkErrorType.UnavailableSymbol ||
            Contains(text, "invalid request", "invalid symbol"))
            return "Exchange.InvalidRequest";
        if (statusCode is >= HttpStatusCode.InternalServerError)
            return "Exchange.UpstreamUnavailable";
        if (sdkType == SdkErrorType.DeserializationFailed ||
            (sdkType is null && Contains(text, "deserializ")) ||
            chain.Any(item => item is JsonException))
            return "Exchange.InvalidResponse";
        if (chain.Any(item => item is HttpRequestException or SocketException))
            return "Exchange.Network";
        return "Exchange.UpstreamUnavailable";
    }

    private static string Describe(string code, string message, Exception rootCause)
    {
        if (code == "Exchange.GeoRestricted")
            return "Access blocked for the request's country or region";
        if (code == "Exchange.InvalidResponse")
            return "Upstream response could not be deserialized (body omitted)";
        // SDK deserialization messages can contain the complete upstream response.
        var bodyStart = message.IndexOf("invalid JSON", StringComparison.OrdinalIgnoreCase);
        if (bodyStart >= 0)
            message = message[..bodyStart] + "invalid JSON (body omitted)";
        if (Contains(message, "<html", "<!doctype"))
            return "Upstream returned an HTML error page (body omitted)";

        // The SDK puts "code: " before the message, and a network error has no code.
        message = message.TrimStart(':', ' ');
        // "An error occurred while sending the request" says nothing: the cause is in the innermost exception.
        if (code == "Exchange.Network" && !message.Contains(rootCause.Message, StringComparison.Ordinal))
            message = $"{message} {rootCause.Message}";
        message = message.Replace('\r', ' ').Replace('\n', ' ');
        return message.Length <= MaxReasonLength ? message : message[..MaxReasonLength];
    }

    private static bool Contains(string value, params ReadOnlySpan<string> candidates)
    {
        foreach (var candidate in candidates)
            if (value.Contains(candidate, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    private static IEnumerable<Exception> Chain(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
            yield return current;
    }
}
