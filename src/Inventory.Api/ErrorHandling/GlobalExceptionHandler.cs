using Inventory.Application.Common.Errors;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Inventory.Api.ErrorHandling;

/// <summary>
/// Maps Application errors to problem-details responses (400 business rule, 403 access denied,
/// 404 not found, 409 concurrency conflict) whose text is written for the operator. Anything
/// else is a last-resort 500: the full exception is written to the local log and the client
/// receives only a generic title and a trace id, so no stack traces, SQL, file paths or other
/// internals are disclosed.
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

        var problem = exception switch
        {
            BusinessRuleException rule => Problem(StatusCodes.Status400BadRequest, rule.Message, rule.Code),
            AccessDeniedException => Problem(StatusCodes.Status403Forbidden, "You are not authorized for this operation."),
            NotFoundException => Problem(StatusCodes.Status404NotFound, "The requested record was not found."),
            ConcurrencyConflictException conflict => Problem(StatusCodes.Status409Conflict, conflict.Message),
            // Malformed or oversized request (bad JSON, wrong value types, body too large): the client's fault, no detail echoed.
            BadHttpRequestException bad => Problem(bad.StatusCode is >= 400 and < 500 ? bad.StatusCode : StatusCodes.Status400BadRequest, "The request could not be read."),
            _ => null,
        };

        if (problem is null)
        {
            LogUnhandledException(logger, exception, httpContext.Request.Method, httpContext.Request.Path, httpContext.TraceIdentifier);
            problem = Problem(StatusCodes.Status500InternalServerError, "An unexpected error occurred.");
        }
        else
        {
            LogHandledError(logger, exception.GetType().Name, httpContext.Request.Method, httpContext.Request.Path, httpContext.TraceIdentifier);
        }

        httpContext.Response.StatusCode = problem.Status!.Value;

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
        }).ConfigureAwait(false);
    }

    private static ProblemDetails Problem(int status, string title, string? code = null)
    {
        var problem = new ProblemDetails { Status = status, Title = title };
        if (code is not null)
        {
            problem.Extensions["code"] = code;
        }

        return problem;
    }

    [LoggerMessage(EventId = 1000, Level = LogLevel.Error,
        Message = "Unhandled exception for {Method} {Path} (trace {TraceId})")]
    private static partial void LogUnhandledException(ILogger logger, Exception exception, string method, PathString path, string traceId);

    [LoggerMessage(EventId = 1001, Level = LogLevel.Information,
        Message = "Request aborted by client for {Method} {Path} (trace {TraceId})")]
    private static partial void LogRequestAborted(ILogger logger, string method, PathString path, string traceId);

    [LoggerMessage(EventId = 1002, Level = LogLevel.Information,
        Message = "{ErrorType} returned for {Method} {Path} (trace {TraceId})")]
    private static partial void LogHandledError(ILogger logger, string errorType, string method, PathString path, string traceId);
}
