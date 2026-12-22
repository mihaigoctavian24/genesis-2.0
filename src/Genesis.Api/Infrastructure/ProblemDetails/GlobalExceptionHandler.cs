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
        var (status, title, code) = exception switch
        {
            BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge } =>
                (StatusCodes.Status413PayloadTooLarge, "The request body is too large", ErrorCodes.PayloadTooLarge),
            BadHttpRequestException => (StatusCodes.Status400BadRequest, "The request is malformed", ErrorCodes.MalformedRequest),
            _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred", ErrorCodes.Unexpected),
        };
        var malformed = status < StatusCodes.Status500InternalServerError;
        var problem = new MvcProblemDetails { Status = status, Title = title };
        problem.Extensions["code"] = code;

        if (malformed)
        {
            LogMalformedRequest(logger, exception);
        }
        else
        {
            LogUnhandledException(logger, exception);
        }

        httpContext.Response.StatusCode = status;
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
