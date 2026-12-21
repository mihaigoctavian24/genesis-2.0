namespace Genesis.Api.Infrastructure.Persistence;

/// <summary>
/// Starts units of work. Public because module Public surfaces (ledger, audit) expose it or its scope.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Opens one connection and one READ COMMITTED transaction and sets the row-level-security context once.
    /// A scope that takes the semester publish lock is opened only by the commitment ledger (<see cref="ILedgerUnitOfWork"/>).
    /// </summary>
    Task<IUnitOfWorkScope> BeginAsync(RlsContext context, CancellationToken ct = default);
}
