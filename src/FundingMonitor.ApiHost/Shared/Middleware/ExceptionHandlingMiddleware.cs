using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace FundingMonitor.ApiHost.Shared.Middleware;

/// <summary>
/// Turns an unhandled exception into a ProblemDetails response of the same shape the framework
/// gives validation errors (type, title, status, traceId). Invalid input never gets here:
/// controllers report it as a 400 under the query parameter's name.
/// </summary>
public sealed class ExceptionHandlingMiddleware(
    RequestDelegate next,
    ILogger<ExceptionHandlingMiddleware> logger,
    IHostApplicationLifetime? lifetime = null)
{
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
        var traceId = Activity.Current?.Id ?? context.TraceIdentifier;
        var cancelled = exception is OperationCanceledException &&
            (context.RequestAborted.IsCancellationRequested || lifetime?.ApplicationStopping.IsCancellationRequested == true);
        context.Items[RequestLoggingMiddleware.ExceptionKey] = exception;
        if (!context.Items.ContainsKey(RequestLoggingMiddleware.ActiveKey))
            logger.Log(cancelled ? LogLevel.Information : LogLevel.Error, cancelled ? null : exception,
                "Request failed: {Method} {Path} [RequestId={RequestId}]", context.Request.Method, context.Request.Path, traceId);
        if (cancelled)
            context.Items[RequestLoggingMiddleware.CancelledKey] = true;

        var problem = exception is OperationCanceledException
            ? new ProblemDetails
            {
                Type = "https://tools.ietf.org/html/rfc9110#section-15.6.4",
                Title = "The service is temporarily unavailable.",
                Status = StatusCodes.Status503ServiceUnavailable
            }
            : new ProblemDetails
            {
                Type = "https://tools.ietf.org/html/rfc9110#section-15.6.1",
                Title = "An error occurred while processing your request.",
                Status = StatusCodes.Status500InternalServerError
            };
        problem.Extensions["traceId"] = traceId;
        context.Response.StatusCode = problem.Status!.Value;
        await context.Response.WriteAsJsonAsync(problem, (System.Text.Json.JsonSerializerOptions?)null,
            "application/problem+json");
    }
}
