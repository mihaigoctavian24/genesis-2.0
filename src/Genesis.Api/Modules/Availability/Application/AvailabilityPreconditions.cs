using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Availability.Public;

namespace Genesis.Api.Modules.Availability.Application;

/// <summary>Turns the <c>If-Match</c> comparison of an Availability write into the refusal the API answers with.</summary>
internal static class AvailabilityPreconditions
{
    /// <summary>
    /// Null when the request's <c>If-Match</c> names <paramref name="currentTag"/> or is <c>*</c>; otherwise 428 (absent),
    /// 400 (not a valid entity-tag list) or 412 (stale), each carrying the current tag.
    /// </summary>
    public static AvailabilityFailure? Check(HttpRequest request, string currentTag)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ConcurrencyHeaders.Evaluate(request, currentTag) switch
        {
            PreconditionOutcome.Match => null,
            PreconditionOutcome.Missing => new AvailabilityFailure(
                StatusCodes.Status428PreconditionRequired,
                ErrorCodes.PreconditionRequired,
                "This change needs an If-Match header with the current entity tag.",
                CurrentETag: currentTag),
            PreconditionOutcome.Malformed => new AvailabilityFailure(
                StatusCodes.Status400BadRequest,
                ErrorCodes.MalformedRequest,
                "The If-Match header is not a valid list of entity tags; send the quoted tag from the ETag header.",
                CurrentETag: currentTag),
            _ => new AvailabilityFailure(
                StatusCodes.Status412PreconditionFailed,
                ErrorCodes.PreconditionFailed,
                "The resource changed since it was read; fetch it again and retry.",
                CurrentETag: currentTag),
        };
    }
}
