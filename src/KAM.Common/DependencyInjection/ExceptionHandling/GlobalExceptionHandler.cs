using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace KAM.Common.DependencyInjection.ExceptionHandling;

/// <summary>
/// Last-resort handler for exceptions that escape a request. Anything a client throws should
/// be caught and converted to a <c>ProblemDetails</c> result at the Service layer; if
/// something slips through, this turns it into a 500 problem response (never a raw stack
/// trace) and logs it with the request's trace identifier.
/// </summary>
/// <remarks>
/// The one exception that isn't ours: a <see cref="BadHttpRequestException"/> is the framework
/// rejecting the request itself (a missing or unreadable body, a body over the size limit) and
/// carries its own 4xx <see cref="BadHttpRequestException.StatusCode"/>. That status is kept,
/// logged at <see cref="LogLevel.Information"/> like any caller mistake, and the framework's
/// message, which names parameters and binding internals, isn't sent to the client.
/// <para>
/// Uses <see cref="IProblemDetailsService"/> (not a hand-written <c>WriteAsJsonAsync</c>) so
/// the 500 body runs through the same <c>CustomizeProblemDetails</c> pipeline — and therefore
/// carries the same <c>traceId</c>/<c>instance</c> — as every other error response in the app.
/// </para>
/// </remarks>
internal sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly IProblemDetailsService _problemDetailsService;
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(IProblemDetailsService problemDetailsService, ILogger<GlobalExceptionHandler> logger)
    {
        _problemDetailsService = problemDetailsService;
        _logger = logger;
    }

    public ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is BadHttpRequestException badRequest)
        {
            return WriteBadRequestAsync(httpContext, badRequest);
        }

        _logger.LogError(
            exception,
            "Unhandled exception while processing {Method} {Path}",
            httpContext.Request.Method,
            httpContext.Request.Path);

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;

        return _problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Title = "An unexpected error occurred.",
                Type = "https://datatracker.ietf.org/doc/html/rfc9110#section-15.6.1",
                Status = StatusCodes.Status500InternalServerError,
                Detail = "Please try again later or contact support.",
            },
        });
    }

    private ValueTask<bool> WriteBadRequestAsync(HttpContext httpContext, BadHttpRequestException exception)
    {
        _logger.LogInformation(
            exception,
            "Rejected malformed request {Method} {Path} with {StatusCode}",
            httpContext.Request.Method,
            httpContext.Request.Path,
            exception.StatusCode);

        httpContext.Response.StatusCode = exception.StatusCode;

        // Type left unset: AddProblemDetails() fills in the RFC 9110 link for the status.
        return _problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Title = "The request could not be read.",
                Status = exception.StatusCode,
                Detail = "Check the request body, its Content-Type, and its size.",
            },
        });
    }
}
