using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Identity.Application;

/// <summary>
/// Translates the database's refusals of Identity writes to problem codes, so a constraint violation never surfaces as a 500.
/// Anything not listed stays unexpected and is rethrown by the caller.
/// </summary>
internal static class IdentityErrors
{
    /// <summary>SQLSTATE of a unique violation.</summary>
    public const string UniqueViolation = "23505";

    private const string CheckViolation = "23514";
    private const string ForeignKeyViolation = "23503";

    /// <summary>Whether <paramref name="exception"/> is a unique-key violation, looking through EF wrappers.</summary>
    public static bool IsUniqueViolation(Exception exception) =>
        PostgresErrors.Unwrap(exception)?.SqlState == UniqueViolation;

    /// <summary>The failure for <paramref name="exception"/>, or null when it is not one the Identity tables report.</summary>
    public static IdentityResult<T>? Translate<T>(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        // The row version changed between the load and the save: the same stale state as a stale If-Match.
        if (exception is DbUpdateConcurrencyException)
        {
            return IdentityResult<T>.Failed(
                StatusCodes.Status412PreconditionFailed,
                ErrorCodes.PreconditionFailed,
                "The resource changed since it was read; fetch it again and retry.");
        }

        return PostgresErrors.Unwrap(exception)?.SqlState switch
        {
            CheckViolation => IdentityResult<T>.Failed(
                StatusCodes.Status422UnprocessableEntity,
                ErrorCodes.ValidationFailed,
                "The request did not pass validation."),

            // A retry that met the key again: another request keeps writing the same rows.
            UniqueViolation => IdentityResult<T>.Failed(
                StatusCodes.Status409Conflict,
                ErrorCodes.IdentityConcurrentChange,
                "A simultaneous request changed the same data; read it again and retry."),

            // A row this one refers to (a group, a faculty, a program) was deleted meanwhile.
            ForeignKeyViolation => IdentityResult<T>.Failed(
                StatusCodes.Status404NotFound,
                ErrorCodes.NotFound,
                "Something the request refers to no longer exists."),
            _ => null,
        };
    }

    /// <summary>Null when the request's <c>If-Match</c> names <paramref name="currentTag"/> or is <c>*</c>; otherwise 428, 400 or 412 with the current tag.</summary>
    public static IdentityFailure? CheckPrecondition(HttpRequest request, string currentTag)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ConcurrencyHeaders.Evaluate(request, currentTag) switch
        {
            PreconditionOutcome.Match => null,
            PreconditionOutcome.Missing => new IdentityFailure(
                StatusCodes.Status428PreconditionRequired,
                ErrorCodes.PreconditionRequired,
                "This change needs an If-Match header with the current entity tag.",
                CurrentETag: currentTag),
            PreconditionOutcome.Malformed => new IdentityFailure(
                StatusCodes.Status400BadRequest,
                ErrorCodes.MalformedRequest,
                "The If-Match header is not a valid list of entity tags; send the quoted tag from the ETag header.",
                CurrentETag: currentTag),
            _ => new IdentityFailure(
                StatusCodes.Status412PreconditionFailed,
                ErrorCodes.PreconditionFailed,
                "The resource changed since it was read; fetch it again and retry.",
                CurrentETag: currentTag),
        };
    }
}
