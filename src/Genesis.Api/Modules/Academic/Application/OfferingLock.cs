using Genesis.Api.Modules.Academic.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>
/// Serialises the writes that replace a whole collection of an offering (its sections with their groups and teachers, its
/// audience, a component and its series). The collections have no row version of their own, so two requests that read the same
/// entity tag could both pass <c>If-Match</c> and both write; holding the offering row for the rest of the transaction makes the
/// second one wait, compute the tag again and be refused with 412. <c>FOR NO KEY UPDATE</c> does not block the foreign-key checks
/// of rows that refer to the offering.
/// </summary>
internal static class OfferingLock
{
    /// <summary>Locks the offering's row in the caller's transaction; the wait is bounded by the scope's <c>lock_timeout</c>.</summary>
    public static Task LockAsync(AcademicDbContext db, Guid offeringId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.Database.ExecuteSqlAsync($"SELECT 1 FROM genesis.course_offering WHERE id = {offeringId} FOR NO KEY UPDATE", ct);
    }
}
