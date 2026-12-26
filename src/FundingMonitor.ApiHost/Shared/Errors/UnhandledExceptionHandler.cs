using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace FundingMonitor.ApiHost.Shared.Errors;

/// <summary>
/// Turns an unhandled exception into a ProblemDetails response of the same shape the framework
/// gives validation errors (type, title, status, traceId). Invalid input never gets here:
/// controllers report it as a 400 under the query parameter's name. The framework itself answers 499 to a
/// request its client has left, and lets an exception through once the response has started. The exception is
/// logged by RequestLoggingMiddleware.
/// </summary>
internal sealed class UnhandledExceptionHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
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
        context.Response.StatusCode = problem.Status!.Value;
        // Writes nothing for a client that does not accept JSON; the status alone is still an answer.
        await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = problem });
        return true;
    }
}
