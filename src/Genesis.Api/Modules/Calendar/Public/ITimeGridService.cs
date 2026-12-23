using Genesis.Api.Infrastructure.Persistence;

namespace Genesis.Api.Modules.Calendar.Public;

/// <summary>Time-grid lookup for other modules (P05 §6.1).</summary>
public interface ITimeGridService
{
    /// <summary>Finds a time grid inside the caller's transaction, or null when it does not exist.</summary>
    Task<TimeGridSummary?> FindAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct);

    /// <summary>The grid itself (its day windows and start times) inside the caller's transaction, or null when it does not exist or its stored definition is not valid.</summary>
    Task<Genesis.Scheduling.Time.TimeGrid?> FindGridAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct);

    /// <summary>
    /// The teaching slots of every time grid inside the caller's transaction: for each ISO day, each allowed start time that fits the
    /// day's window for a session of the grid's length. Slots that several grids share are listed once; a grid whose stored definition
    /// is not valid or that allows any aligned start (no declared start times) contributes none. Ordered by day, then start.
    /// </summary>
    Task<IReadOnlyList<TimeSlot>> ListSlotsAsync(IUnitOfWorkScope scope, CancellationToken ct);
}

/// <summary>One teaching slot of a time grid.</summary>
/// <param name="Day">ISO weekday, 1 = Monday to 7 = Sunday.</param>
/// <param name="Start">Start time of day, in the institution's time zone.</param>
/// <param name="End">End time of day, exclusive.</param>
public sealed record TimeSlot(int Day, TimeOnly Start, TimeOnly End);

/// <summary>The length of a tick and of a teaching session on a time grid.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="TickMinutes">Length of one grid tick in minutes.</param>
/// <param name="SessionMinutes">Minutes of one teaching session on the grid.</param>
/// <param name="WidestWindowMinutes">Minutes of the widest day window of the grid; 0 when no window can be read.</param>
public sealed record TimeGridSummary(Guid Id, int TickMinutes, int SessionMinutes, int WidestWindowMinutes = 0);
