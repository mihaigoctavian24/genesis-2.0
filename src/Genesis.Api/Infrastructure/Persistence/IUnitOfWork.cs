namespace Genesis.Api.Infrastructure.Persistence;

/// <summary>
/// Starts units of work. Public because module Public surfaces (ledger, audit) expose it or its scope.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Opens one connection and one READ COMMITTED transaction and sets the row-level-security context once.
    /// With <paramref name="ledgerSemesterId"/> the semester's publish lock is the first statement of the transaction.
    /// </summary>
    Task<IUnitOfWorkScope> BeginAsync(RlsContext context, Guid? ledgerSemesterId = null, CancellationToken ct = default);
}
