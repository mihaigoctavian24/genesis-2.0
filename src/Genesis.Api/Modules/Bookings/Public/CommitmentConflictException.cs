namespace Genesis.Api.Modules.Bookings.Public;

/// <summary>
/// The registry refused a write. Carries the stable error code and the constraint name only, never SQL text, so a
/// caller can translate it into a response without leaking internals.
/// </summary>
public sealed class CommitmentConflictException : Exception
{
    public CommitmentConflictException(string code, string sqlState, string? constraintName, bool retryable, Exception? inner = null)
        : base($"The commitment registry refused the write ({code}).", inner)
    {
        Code = code;
        SqlState = sqlState;
        ConstraintName = constraintName;
        IsRetryable = retryable;
    }

    /// <summary>Dotted error code, one of the <c>commitment.*</c> values of <c>ErrorCodes</c>.</summary>
    public string Code { get; }

    public string? ConstraintName { get; }

    public string SqlState { get; }

    /// <summary>Whether the whole transaction may be retried (deadlock, or the semester lock not granted within the lock timeout).</summary>
    public bool IsRetryable { get; }
}
