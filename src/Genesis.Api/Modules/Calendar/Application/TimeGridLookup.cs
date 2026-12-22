using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Calendar.Persistence;
using Genesis.Api.Modules.Calendar.Public;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Calendar.Application;

/// <summary>
/// Time-grid lookup for the other modules (<see cref="ITimeGridService"/>). It reads in the caller's transaction and holds no
/// unit of work, so it keeps the promise of a scope-taking port.
/// </summary>
internal sealed class TimeGridLookup : ITimeGridService
{
    /// <inheritdoc />
    public async Task<TimeGridSummary?> FindAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<CalendarDbContext>();
        var grid = await db.TimeGrids.AsNoTracking().FirstOrDefaultAsync(g => g.Id == id, ct);
        return grid is null ? null : new TimeGridSummary(grid.Id, grid.TickMinutes, grid.SessionMinutes, Widest(grid));
    }

    /// <inheritdoc />
    public async Task<Genesis.Scheduling.Time.TimeGrid?> FindGridAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<CalendarDbContext>();
        var grid = await db.TimeGrids.AsNoTracking().FirstOrDefaultAsync(g => g.Id == id, ct);
        if (grid is null)
        {
            return null;
        }

        try
        {
            return TimeGridJson.ToGrid(grid.TickMinutes, grid.DayWindowJson, grid.StartTimesJson);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TimeSlot>> ListSlotsAsync(IUnitOfWorkScope scope, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<CalendarDbContext>();
        var rows = await db.TimeGrids.AsNoTracking().ToListAsync(ct);
        var slots = new SortedSet<TimeSlot>(Comparer<TimeSlot>.Create((a, b) =>
            a.Day != b.Day ? a.Day.CompareTo(b.Day) : a.Start != b.Start ? a.Start.CompareTo(b.Start) : a.End.CompareTo(b.End)));
        foreach (var row in rows)
        {
            Genesis.Scheduling.Time.TimeGrid? grid;
            try
            {
                grid = TimeGridJson.ToGrid(row.TickMinutes, row.DayWindowJson, row.StartTimesJson);
            }
            catch (InvalidDataException)
            {
                continue;
            }

            if (grid is null || grid.StartTimes.IsEmpty)
            {
                continue;
            }

            for (var day = 1; day <= 7; day++)
            {
                if (grid.WindowOf(day) is null)
                {
                    continue;
                }

                foreach (var start in grid.StartTimes)
                {
                    if (grid.CanStart(day, start, row.SessionMinutes))
                    {
                        slots.Add(new TimeSlot(day, start, start.AddMinutes(row.SessionMinutes)));
                    }
                }
            }
        }

        return [.. slots];
    }

    // A grid whose stored windows cannot be read has no widest window; the callers then skip the check that needs it.
    private static int Widest(Domain.TimeGrid grid)
    {
        try
        {
            return TimeGridJson.WidestWindowMinutes(TimeGridJson.ToApi(grid.DayWindowJson, grid.StartTimesJson).DayWindow);
        }
        catch (InvalidDataException)
        {
            return 0;
        }
    }
}
