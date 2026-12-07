using FundingMonitor.ApiHost.Shared.ProblemDetails;
using System.Diagnostics;
using System.Text.Json;

namespace FundingMonitor.ApiHost.Shared.Middleware;

/// <summary>
///     Middleware для глобальной обработки исключений в HTTP pipeline
/// </summary>
public class ExceptionHandlingMiddleware(
    RequestDelegate next,
    ILogger<ExceptionHandlingMiddleware> logger,
    IHostApplicationLifetime? lifetime = null)
{
    private const string ErrorTypeBase = "https://api.fundingmonitor.dev/errors/";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        // Once headers are sent the status cannot change and a problem body would corrupt the
        // response: let the exception through so the server aborts the connection.
        catch (Exception ex) when (!context.Response.HasStarted)
        {
            await HandleExceptionAsync(context, ex);
        }
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        var requestId = Activity.Current?.Id ?? context.TraceIdentifier;
        var path = context.Request.Path;
        var problemDetails = CreateProblemDetails(exception, path, requestId);

        var cancelled = exception is OperationCanceledException &&
            (context.RequestAborted.IsCancellationRequested || lifetime?.ApplicationStopping.IsCancellationRequested == true);
        var level = cancelled ? LogLevel.Information
            : problemDetails.Status < 500 ? LogLevel.Warning : LogLevel.Error;
        context.Items[RequestLoggingMiddleware.ExceptionKey] = exception;
        if (!context.Items.ContainsKey(RequestLoggingMiddleware.ActiveKey))
            logger.Log(level, cancelled ? null : exception,
                "Request failed: {Method} {Path} [RequestId={RequestId}]", context.Request.Method, path, requestId);
        if (cancelled)
            context.Items[RequestLoggingMiddleware.CancelledKey] = true;

        context.Response.ContentType = "application/problem+json";
        context.Response.StatusCode = problemDetails.Status;
        // Serialize the runtime type so the validation errors are included.
        await context.Response.WriteAsync(
            JsonSerializer.Serialize(problemDetails, problemDetails.GetType(), JsonOptions));
    }

    private static ApiProblemDetails CreateProblemDetails(Exception exception, string path, string requestId) =>
        exception switch
        {
            ArgumentException argEx => new ApiValidationProblemDetails
            {
                Type = ErrorTypeBase + "validation-error",
                Title = "Validation Error",
                Status = StatusCodes.Status400BadRequest,
                Detail = argEx.Message,
                Instance = path,
                RequestId = requestId,
                Timestamp = DateTime.UtcNow,
                Errors = new Dictionary<string, string[]> { [argEx.ParamName ?? "unknown"] = [argEx.Message] }
            },
            KeyNotFoundException => Create(StatusCodes.Status404NotFound, "not-found", "Not Found",
                "The requested resource was not found", path, requestId),
            // Exchange API errors: the details are not passed to the client.
            HttpRequestException => Create(StatusCodes.Status502BadGateway, "server-error", "Bad Gateway",
                "Exchange API error", path, requestId),
            TimeoutException => Create(StatusCodes.Status504GatewayTimeout, "timeout", "Gateway Timeout",
                "The upstream server failed to respond in time", path, requestId),
            OperationCanceledException => Create(StatusCodes.Status503ServiceUnavailable, "service-unavailable",
                "Service Unavailable", "The service is temporarily unavailable", path, requestId),
            _ => Create(StatusCodes.Status500InternalServerError, "server-error", "Internal Server Error",
                "An error occurred while processing your request", path, requestId)
        };

    private static ApiProblemDetails Create(
        int status, string type, string title, string detail, string path, string requestId) => new()
    {
        Type = ErrorTypeBase + type,
        Title = title,
        Status = status,
        Detail = detail,
        Instance = path,
        RequestId = requestId,
        Timestamp = DateTime.UtcNow
    };
}
