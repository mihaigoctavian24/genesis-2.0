namespace Genesis.Api.Infrastructure.Persistence;

/// <summary>
/// Opens the units of work of the commitment ledger. Separate from <see cref="IUnitOfWork"/> so that only module
/// Bookings, the owner of the registry, can open a scope that holds a semester's publish lock (ADR-0005, ADR-0014); an
/// architecture rule keeps every other module off this interface.
/// </summary>
internal interface ILedgerUnitOfWork
{
    /// <summary>
    /// Like <see cref="IUnitOfWork.BeginAsync"/>, with the publish lock of <paramref name="semesterId"/> as the first
    /// statement that touches data.
    /// </summary>
    Task<IUnitOfWorkScope> BeginLedgerAsync(Guid semesterId, RlsContext context, CancellationToken ct = default);
}
