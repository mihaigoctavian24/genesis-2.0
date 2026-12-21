using Genesis.Api.Infrastructure.Persistence;

namespace Genesis.Api.Modules.Bookings.Public;

/// <summary>
/// One ledger transaction on one semester. Refusals of the registry surface as <see cref="CommitmentConflictException"/>.
/// Disposing without <see cref="CommitAsync"/> rolls back.
/// </summary>
public interface ILedgerTransaction : IAsyncDisposable
{
    /// <summary>The unit-of-work scope, for writing audit events in the same transaction.</summary>
    IUnitOfWorkScope Scope { get; }

    /// <summary>
    /// Inserts the drafts in one statement; returns the number of rows written. A draft that breaks one of the registry's
    /// own rules (interval, kinds, status and expiry, semester) is refused with <see cref="ArgumentException"/> before any SQL.
    /// </summary>
    Task<int> InsertBatchAsync(IReadOnlyList<CommitmentDraft> drafts, CancellationToken ct = default);

    /// <summary>
    /// Turns the unexpired held commitments of a source in this semester into confirmed ones that no longer expire;
    /// returns the rows changed. Row-level security silently skips rows the actor may not write, so a count below the
    /// number of held rows the caller expects means a partial confirmation.
    /// </summary>
    Task<int> ConfirmHeldAsync(string sourceKind, Guid sourceId, CancellationToken ct = default);

    /// <summary>
    /// Cancels the active commitments of a source in this semester; returns the rows changed. As with confirmation, rows
    /// the actor may not write are skipped silently, so compare the count with the expected one.
    /// </summary>
    Task<int> CancelBySourceAsync(string sourceKind, Guid sourceId, CancellationToken ct = default);

    /// <summary>
    /// The active commitments that overlap any of the probes on the same resource, including rows written
    /// under a force-majeure override (<see cref="CommitmentOverlap.OverrideId"/>).
    /// </summary>
    Task<IReadOnlyList<CommitmentOverlap>> FindOverlapsAsync(IReadOnlyList<CommitmentDraft> probes, CancellationToken ct = default);

    /// <summary>Commits; checks deferred to commit time (override coverage) are reported here.</summary>
    Task CommitAsync(CancellationToken ct = default);
}
