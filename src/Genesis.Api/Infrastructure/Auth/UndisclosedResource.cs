using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.ProblemDetails;

namespace Genesis.Api.Infrastructure.Auth;

/// <summary>
/// The answer for a resource the caller may not know about: the same 404 as for one that does not exist, so a refusal never
/// tells whether the resource is there (D-22).
/// </summary>
internal static class UndisclosedResource
{
    /// <summary>The text of the problem; identical for a missing and an undisclosed resource.</summary>
    public const string Detail = "The resource does not exist.";

    /// <summary>The 404 problem response.</summary>
    public static IResult NotFound() => ProblemResults.Problem(StatusCodes.Status404NotFound, ErrorCodes.NotFound, Detail);
}
