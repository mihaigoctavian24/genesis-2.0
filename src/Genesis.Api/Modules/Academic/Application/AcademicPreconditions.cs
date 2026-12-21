using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Academic.Public;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>Turns the <c>If-Match</c> comparison of an Academic write into the refusal the API answers with.</summary>
internal static class AcademicPreconditions
{
    /// <summary>
    /// Null when the request's <c>If-Match</c> names <paramref name="currentTag"/> or is <c>*</c>; otherwise 428 (absent),
    /// 400 (not a valid entity-tag list) or 412 (stale), each carrying the current tag.
    /// </summary>
    public static AcademicFailure? Check(HttpRequest request, string currentTag)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ConcurrencyHeaders.Evaluate(request, currentTag) switch
        {
            PreconditionOutcome.Match => null,
            PreconditionOutcome.Missing => new AcademicFailure(
                StatusCodes.Status428PreconditionRequired,
                ErrorCodes.PreconditionRequired,
                "This change needs an If-Match header with the current entity tag.",
                CurrentETag: currentTag),
            PreconditionOutcome.Malformed => new AcademicFailure(
                StatusCodes.Status400BadRequest,
                ErrorCodes.MalformedRequest,
                "The If-Match header is not a valid list of entity tags; send the quoted tag from the ETag header.",
                CurrentETag: currentTag),
            _ => new AcademicFailure(
                StatusCodes.Status412PreconditionFailed,
                ErrorCodes.PreconditionFailed,
                "The resource changed since it was read; fetch it again and retry.",
                CurrentETag: currentTag),
        };
    }

    /// <summary>
    /// Like <see cref="Check"/>, for a resource whose row tag a client only gets back from its own write: a list carries the tag
    /// of the whole collection, so a stale row tag is still accepted when the request names the current tag of the collection
    /// (<paramref name="collectionTag"/> is computed only then).
    /// </summary>
    public static async Task<AcademicFailure?> CheckRowOrCollectionAsync(HttpRequest request, string rowTag, Func<Task<string>> collectionTag)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(collectionTag);

        var refused = Check(request, rowTag);
        if (refused is not { Status: StatusCodes.Status412PreconditionFailed })
        {
            return refused;
        }

        return Check(request, await collectionTag()) is null ? null : refused;
    }
}
