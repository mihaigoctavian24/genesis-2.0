using Genesis.Api.Infrastructure.Persistence;

namespace Genesis.Api.Modules.Calendar.Public;

/// <summary>Time-grid lookup for other modules (P05 §6.1).</summary>
public interface ITimeGridService
{
    /// <summary>Finds a time grid inside the caller's transaction, or null when it does not exist.</summary>
    Task<TimeGridSummary?> FindAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct);

    /// <summary>The grid itself (its day windows and start times) inside the caller's transaction, or null when it does not exist or its stored definition is not valid.</summary>
    Task<Genesis.Scheduling.Time.TimeGrid?> FindGridAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct);
}

/// <summary>The length of a tick and of a teaching session on a time grid.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="TickMinutes">Length of one grid tick in minutes.</param>
/// <param name="SessionMinutes">Minutes of one teaching session on the grid.</param>
/// <param name="WidestWindowMinutes">Minutes of the widest day window of the grid; 0 when no window can be read.</param>
public sealed record TimeGridSummary(Guid Id, int TickMinutes, int SessionMinutes, int WidestWindowMinutes = 0);
