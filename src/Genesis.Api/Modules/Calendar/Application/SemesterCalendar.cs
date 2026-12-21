using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Calendar.Public;

namespace Genesis.Api.Modules.Calendar.Application;

/// <summary>
/// The read surface of the calendar for the planning and timetable modules. The scope-taking overload reads in the caller's
/// transaction; the other opens one read-only transaction of its own through <see cref="CalendarReadScope"/> and answers every
/// question from memory afterwards. The type holds no unit of work itself, so it keeps the promise of a scope-taking port.
/// </summary>
internal sealed class SemesterCalendar(CalendarReadScope readScope, SemesterCalendarReader reader) : ISemesterCalendar
{
    /// <inheritdoc />
    public Task<SemesterCalendarView?> GetAsync(Guid semesterId, CancellationToken ct) =>
        readScope.ReadAsync(scope => reader.GetAsync(scope, semesterId, ct), ct);

    /// <inheritdoc />
    public Task<SemesterCalendarView?> GetAsync(IUnitOfWorkScope scope, Guid semesterId, CancellationToken ct) =>
        reader.GetAsync(scope, semesterId, ct);
}
