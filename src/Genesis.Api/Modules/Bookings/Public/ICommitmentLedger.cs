using Genesis.Api.Infrastructure.Persistence;

namespace Genesis.Api.Modules.Bookings.Public;

/// <summary>
/// The only way to write the commitment registry (ADR-0005, ADR-0014): every transaction takes the semester's
/// publish lock before anything else.
/// </summary>
public interface ICommitmentLedger
{
    /// <summary>
    /// Opens a READ COMMITTED transaction whose first statement is the semester lock, batched with the setting of
    /// <paramref name="context"/>. A second transaction on the same semester waits here until the first one ends.
    /// </summary>
    Task<ILedgerTransaction> BeginAsync(Guid semesterId, RlsContext context, CancellationToken ct = default);
}
