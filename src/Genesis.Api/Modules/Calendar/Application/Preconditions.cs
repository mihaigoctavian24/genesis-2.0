using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.ProblemDetails;

namespace Genesis.Api.Modules.Calendar.Application;

/// <summary>Turns the <c>If-Match</c> comparison of a write into the refusal the API answers with.</summary>
internal static class Preconditions
{
    /// <summary>Null when the request's <c>If-Match</c> names <paramref name="currentTag"/>; otherwise 428 (absent) or 412 (stale) carrying the current tag.</summary>
    public static CalendarFailure? Check(HttpRequest request, string currentTag)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ConcurrencyHeaders.Evaluate(request, currentTag) switch
        {
            PreconditionOutcome.Match => null,
            PreconditionOutcome.Missing => new CalendarFailure(
                StatusCodes.Status428PreconditionRequired,
                ErrorCodes.PreconditionRequired,
                "This change needs an If-Match header with the current entity tag.",
                CurrentETag: currentTag),
            _ => new CalendarFailure(
                StatusCodes.Status412PreconditionFailed,
                ErrorCodes.PreconditionFailed,
                "The resource changed since it was read; fetch it again and retry.",
                CurrentETag: currentTag),
        };
    }
}
