using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Bookings.Public;

namespace Genesis.Api.Modules.Bookings.Application;

/// <summary>Maps the registry's refusals to <see cref="CommitmentConflictException"/>; anything else is not a conflict.</summary>
internal static class LedgerErrors
{
    private const string ExclusionViolation = "23P01";
    private const string SemesterLockMissing = "GN001";
    private const string InsufficientPrivilege = "42501";
    private const string NoOverlapConstraint = "commitment_no_overlap";
    private const string OverrideCoverageConstraint = "commitment_override_coverage";

    /// <summary>The typed conflict for <paramref name="exception"/>, or null when the failure is not one the registry reports.</summary>
    public static CommitmentConflictException? Translate(Exception exception)
    {
        if (exception is CommitmentConflictException already)
        {
            return already;
        }

        var postgres = PostgresErrors.Unwrap(exception);
        if (postgres is null)
        {
            return null;
        }

        var code = postgres.SqlState switch
        {
            ExclusionViolation when postgres.ConstraintName == NoOverlapConstraint => ErrorCodes.CommitmentOverlap,
            ExclusionViolation when postgres.ConstraintName == OverrideCoverageConstraint => ErrorCodes.CommitmentOverrideCoverage,
            SemesterLockMissing => ErrorCodes.CommitmentSemesterLockMissing,
            PostgresErrors.DeadlockDetected => ErrorCodes.CommitmentDeadlock,
            PostgresErrors.LockNotAvailable => ErrorCodes.CommitmentSemesterBusy,
            InsufficientPrivilege => ErrorCodes.CommitmentForbidden,
            _ => null,
        };

        return code is null
            ? null
            : new CommitmentConflictException(code, postgres.SqlState, postgres.ConstraintName, postgres.SqlState is PostgresErrors.DeadlockDetected or PostgresErrors.LockNotAvailable, exception);
    }
}
