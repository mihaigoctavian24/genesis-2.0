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
    private const string CheckViolation = "23514";
    private const string ForeignKeyViolation = "23503";
    private const string DataException = "22000";
    private const string CommitmentConstraintPrefix = "commitment_";

    // The server's text for a row refused by a policy's WITH CHECK (PostgreSQL has no dedicated SQLSTATE or field for it;
    // the API's connections use the default English messages).
    private const string RowSecurityViolation = "new row violates row-level security policy";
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
            // Only a row the actor may not write; a missing grant is a deployment defect and stays unexpected.
            InsufficientPrivilege when postgres.MessageText.StartsWith(RowSecurityViolation, StringComparison.Ordinal) => ErrorCodes.CommitmentForbidden,
            CheckViolation or ForeignKeyViolation when IsCommitmentConstraint(postgres.ConstraintName) => ErrorCodes.CommitmentInvalid,

            // tstzrange(starts, ends) with ends before starts: the only plain data exception the ledger's statements raise.
            DataException => ErrorCodes.CommitmentInvalid,
            _ => null,
        };

        return code is null
            ? null
            : new CommitmentConflictException(code, postgres.SqlState, postgres.ConstraintName, postgres.SqlState is PostgresErrors.DeadlockDetected or PostgresErrors.LockNotAvailable, exception);
    }

    private static bool IsCommitmentConstraint(string? constraintName) =>
        constraintName is not null && constraintName.StartsWith(CommitmentConstraintPrefix, StringComparison.Ordinal);
}
