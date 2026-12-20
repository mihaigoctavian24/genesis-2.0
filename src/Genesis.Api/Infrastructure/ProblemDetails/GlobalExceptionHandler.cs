using Microsoft.AspNetCore.Diagnostics;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Genesis.Api.Infrastructure.ProblemDetails;

/// <summary>Turns unhandled exceptions into generic problems; the exception itself is only logged, never returned.</summary>
internal sealed partial class GlobalExceptionHandler(IProblemDetailsService problems, ILogger<GlobalExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        // Only the request pipeline's own parse failures are the caller's fault; a JsonException from server code
        // (stored data, a downstream response) is a defect and stays on the 500 path.
        var malformed = exception is BadHttpRequestException;
        var problem = malformed
            ? new MvcProblemDetails { Status = StatusCodes.Status400BadRequest, Title = "The request is malformed" }
            : new MvcProblemDetails { Status = StatusCodes.Status500InternalServerError, Title = "An unexpected error occurred" };
        problem.Extensions["code"] = malformed ? ErrorCodes.MalformedRequest : ErrorCodes.Unexpected;

        if (malformed)
        {
            LogMalformedRequest(logger, exception);
        }
        else
        {
            LogUnhandledException(logger, exception);
        }

        httpContext.Response.StatusCode = malformed ? StatusCodes.Status400BadRequest : StatusCodes.Status500InternalServerError;
        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Malformed request rejected")]
    private static partial void LogMalformedRequest(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception while processing a request")]
    private static partial void LogUnhandledException(ILogger logger, Exception exception);
}
