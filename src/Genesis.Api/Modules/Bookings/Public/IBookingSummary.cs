using Genesis.Api.Infrastructure.Persistence;

namespace Genesis.Api.Modules.Bookings.Public;

/// <summary>Counts over the bookings of the general secretariat, for the modules that summarise them (P05 §6.1).</summary>
public interface IBookingSummary
{
    /// <summary>
    /// How many bookings of the general secretariat (bookings that belong to no faculty) have a live commitment on a room that
    /// overlaps [<paramref name="from"/>, <paramref name="to"/>) in the semester, read in the caller's transaction.
    /// </summary>
    Task<int> CountGeneralSecretariatBookingsAsync(IUnitOfWorkScope scope, Guid semesterId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct);
}
