using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Genesis.Api.Infrastructure.Persistence;

/// <summary>
/// One transaction shared by every module DbContext created from it. Public because module Public surfaces
/// expose it; the implementation stays internal. Disposing without <see cref="CommitAsync"/> rolls back.
/// </summary>
public interface IUnitOfWorkScope : IAsyncDisposable
{
    NpgsqlConnection Connection { get; }

    NpgsqlTransaction Transaction { get; }

    RlsContext Context { get; }

    /// <summary>The semester whose publish lock the scope holds, for a ledger scope; null otherwise.</summary>
    Guid? LedgerSemesterId { get; }

    /// <summary>A context of type <typeparamref name="TContext"/> that runs on this scope's connection and transaction.</summary>
    TContext CreateDbContext<TContext>()
        where TContext : DbContext;

    /// <summary>Whether a step of the unit of work failed; a failed scope refuses <see cref="CommitAsync"/>.</summary>
    bool IsFailed { get; }

    /// <summary>
    /// Records that a step failed. PostgreSQL answers COMMIT on an aborted transaction with a silent rollback, and a
    /// failure behind a savepoint leaves the transaction healthy but incomplete; either way the work must not commit.
    /// </summary>
    void MarkFailed();

    /// <summary>
    /// Registers an action that runs once after <see cref="CommitAsync"/> has committed, in registration order. Each action is
    /// isolated: one that throws is logged (exception type only) and neither fails the commit nor stops the next. Actions
    /// are discarded when the scope is rolled back or disposed without a commit.
    /// </summary>
    void AfterCommit(Func<CancellationToken, ValueTask> action);

    /// <summary>
    /// Commits; throws <see cref="InvalidOperationException"/> when the scope was marked failed. Once called, the commit
    /// and the after-commit actions run to the end even if <paramref name="ct"/> is cancelled (the actions receive
    /// <see cref="CancellationToken.None"/>), so a disconnecting client cannot leave a committed change without them.
    /// </summary>
    Task CommitAsync(CancellationToken ct = default);
}
