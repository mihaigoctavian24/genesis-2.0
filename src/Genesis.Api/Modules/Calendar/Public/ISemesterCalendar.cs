using Genesis.Api.Infrastructure.Persistence;
using Genesis.Scheduling.Model;

namespace Genesis.Api.Modules.Calendar.Public;

/// <summary>
/// The read surface of the Calendar module for the planning and timetable modules (P05 §6.1): the weeks of a semester,
/// the week masks of its delivery periods and holidays, and the planning phase of a date.
/// </summary>
public interface ISemesterCalendar
{
    /// <summary>Loads the calendar of a semester, or null when the semester does not exist or is not visible to the caller.</summary>
    Task<SemesterCalendarView?> GetAsync(Guid semesterId, CancellationToken ct);

    /// <summary>
    /// Loads the calendar of a semester inside the caller's transaction, so it sees what the caller has written and not yet
    /// committed (a delivery period just added, for instance). Null when the semester does not exist or is not visible.
    /// </summary>
    Task<SemesterCalendarView?> GetAsync(IUnitOfWorkScope scope, Guid semesterId, CancellationToken ct);
}

/// <summary>One teaching week of a semester.</summary>
/// <param name="WeekNo">Week number, from 1.</param>
/// <param name="Monday">Monday of the week.</param>
/// <param name="Parity">Either <c>odd</c> or <c>even</c>.</param>
public sealed record SemesterWeekView(int WeekNo, DateOnly Monday, string Parity);

/// <summary>The calendar of one semester, loaded once and queried in memory.</summary>
public abstract class SemesterCalendarView
{
    /// <summary>The semester this view describes.</summary>
    public abstract Guid SemesterId { get; }

    /// <summary>The teaching weeks, numbered 1..N.</summary>
    public abstract IReadOnlyList<SemesterWeekView> Weeks { get; }

    /// <summary>The teaching week that contains the date, or null for a date outside every teaching week.</summary>
    public abstract int? WeekOf(DateOnly date);

    /// <summary>The weeks of the delivery period with this identifier; empty when there is no such period.</summary>
    public abstract WeekMask PeriodMask(Guid periodId);

    /// <summary>The weeks of the delivery period with this code; empty when there is no such period.</summary>
    public abstract WeekMask PeriodMask(string code);

    /// <summary>The identifier of the delivery period with this code, or null when the semester has no such period.</summary>
    public abstract Guid? PeriodId(string code);

    /// <summary>The weeks in which the ISO weekday (1 = Monday) is a holiday or a no-teaching day, university-wide or for the faculty.</summary>
    public abstract WeekMask HolidayMask(int isoDay, Guid? facultyId);

    /// <summary>
    /// The number of the planning phase whose window contains the date, or null when none does. Windows may overlap; on an
    /// overlap day the highest such phase is answered, the latest one that has started.
    /// </summary>
    public abstract int? CurrentPhase(DateOnly date);
}
