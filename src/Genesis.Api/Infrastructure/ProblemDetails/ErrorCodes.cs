namespace Genesis.Api.Infrastructure.ProblemDetails;

/// <summary>Stable, machine-readable error codes carried in the <c>code</c> member of problem responses.</summary>
public static class ErrorCodes
{
    public const string Unauthenticated = "auth.unauthenticated";

    public const string Forbidden = "auth.forbidden";

    public const string MalformedRequest = "request.malformed";

    public const string NotFound = "resource.not_found";

    public const string RateLimitExceeded = "rate_limit.exceeded";

    public const string Unexpected = "platform.unexpected";

    public const string CommitmentOverlap = "commitment.overlap";

    public const string CommitmentOverrideCoverage = "commitment.override_coverage";

    public const string CommitmentSemesterLockMissing = "commitment.semester_lock_missing";

    public const string CommitmentDeadlock = "commitment.deadlock";

    public const string CommitmentForbidden = "commitment.forbidden";

    /// <summary>The registry refused a malformed commitment: a check or foreign key of the table, or an invalid interval.</summary>
    public const string CommitmentInvalid = "commitment.invalid";

    /// <summary>The semester lock was not granted within the lock timeout; the whole operation may be retried.</summary>
    public const string CommitmentSemesterBusy = "commitment.semester_busy";

    /// <summary>The default code for a status that has no dedicated domain code.</summary>
    public static string ForStatus(int status) => status switch
    {
        StatusCodes.Status400BadRequest => MalformedRequest,
        StatusCodes.Status401Unauthorized => Unauthenticated,
        StatusCodes.Status403Forbidden => Forbidden,
        StatusCodes.Status404NotFound => NotFound,
        StatusCodes.Status429TooManyRequests => RateLimitExceeded,
        >= 500 => Unexpected,
        _ => "request.rejected",
    };
}
