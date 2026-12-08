using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Inventory.Api.ErrorHandling;

/// <summary>
/// Last-resort handler for unhandled exceptions. The full exception is written to the local
/// log; the client receives a generic 500 problem-details response with only a trace id, so
/// no stack traces, SQL, file paths or other internals are disclosed.
/// </summary>
internal sealed partial class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(exception);

        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            LogRequestAborted(logger, httpContext.Request.Method, httpContext.Request.Path, httpContext.TraceIdentifier);
            return true;
        }

        LogUnhandledException(logger, exception, httpContext.Request.Method, httpContext.Request.Path, httpContext.TraceIdentifier);

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "An unexpected error occurred.",
            },
        }).ConfigureAwait(false);
    }

    [LoggerMessage(EventId = 1000, Level = LogLevel.Error,
        Message = "Unhandled exception for {Method} {Path} (trace {TraceId})")]
    private static partial void LogUnhandledException(ILogger logger, Exception exception, string method, PathString path, string traceId);

    [LoggerMessage(EventId = 1001, Level = LogLevel.Information,
        Message = "Request aborted by client for {Method} {Path} (trace {TraceId})")]
    private static partial void LogRequestAborted(ILogger logger, string method, PathString path, string traceId);
}
