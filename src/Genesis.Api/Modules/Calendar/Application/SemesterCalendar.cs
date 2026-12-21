using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Calendar.Persistence;
using Genesis.Api.Modules.Calendar.Public;
using Genesis.Scheduling.Calendar;
using Genesis.Scheduling.Model;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Calendar.Application;

/// <summary>
/// The read surface of the calendar for the planning and timetable modules: loads the weeks, periods, exceptions and phases
/// of a semester once, in one read-only transaction, and answers every question from memory afterwards.
/// </summary>
internal sealed class SemesterCalendar(IUnitOfWork unitOfWork, ICallerContext caller, CalendarAccess access) : ISemesterCalendar
{
    /// <inheritdoc />
    public async Task<SemesterCalendarView?> GetAsync(Guid semesterId, CancellationToken ct)
    {
        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await using var db = scope.CreateDbContext<CalendarDbContext>();

        var loaded = await access.LoadVisibleSemesterAsync(db, semesterId, forWrite: false, ct);
        if (!loaded.IsSuccess)
        {
            return null;
        }

        var weeks = await db.TeachingWeeks.AsNoTracking().Where(w => w.SemesterId == semesterId).OrderBy(w => w.WeekNo).ToListAsync(ct);
        var periods = await db.DeliveryPeriods.AsNoTracking().Where(p => p.SemesterId == semesterId).ToListAsync(ct);
        var days = await db.CalendarExceptions.AsNoTracking().Where(e => e.SemesterId == semesterId).ToListAsync(ct);
        var phases = await db.PlanningPhases.AsNoTracking().Where(p => p.SemesterId == semesterId).OrderBy(p => p.PhaseNo).ToListAsync(ct);

        return new Snapshot(
            semesterId,
            (loaded.Value.StartDate, loaded.Value.EndDate),
            [.. weeks.Select(w => new SemesterWeekView(w.WeekNo, w.Monday, w.Parity ?? (w.WeekNo % 2 == 1 ? "odd" : "even")))],
            periods.ToDictionary(p => p.Id, p => p.WeekMask),
            periods.ToDictionary(p => p.Code, p => p.WeekMask, StringComparer.Ordinal),
            [.. days.Select(e => new CalendarDay(e.Day, e.Kind, e.FacultyId))],
            [.. phases.Select(p => (p.PhaseNo, p.StartsOn, p.EndsOn))]);
    }

    private sealed class Snapshot : SemesterCalendarView
    {
        private readonly SemesterWeeks _weeks;
        private readonly IReadOnlyDictionary<Guid, WeekMask> _byId;
        private readonly IReadOnlyDictionary<string, WeekMask> _byCode;
        private readonly IReadOnlyList<CalendarDay> _days;
        private readonly IReadOnlyList<(int No, DateOnly Start, DateOnly End)> _phases;

        public Snapshot(
            Guid semesterId,
            (DateOnly Start, DateOnly End) dates,
            IReadOnlyList<SemesterWeekView> weeks,
            IReadOnlyDictionary<Guid, WeekMask> byId,
            IReadOnlyDictionary<string, WeekMask> byCode,
            IReadOnlyList<CalendarDay> days,
            IReadOnlyList<(int No, DateOnly Start, DateOnly End)> phases)
        {
            SemesterId = semesterId;
            Weeks = weeks;
            _weeks = new SemesterWeeks([.. weeks.Select(w => new ProposedWeek(w.WeekNo, w.Monday))], dates.Start, dates.End);
            _byId = byId;
            _byCode = byCode;
            _days = days;
            _phases = phases;
        }

        public override Guid SemesterId { get; }

        public override IReadOnlyList<SemesterWeekView> Weeks { get; }

        public override int? WeekOf(DateOnly date) => _weeks.WeekOf(date);

        public override WeekMask PeriodMask(Guid periodId) => _byId.GetValueOrDefault(periodId);

        public override WeekMask PeriodMask(string code) => code is null ? WeekMask.Empty : _byCode.GetValueOrDefault(code);

        public override WeekMask HolidayMask(int isoDay, Guid? facultyId) => _weeks.HolidayMask(isoDay, facultyId, _days);

        public override int? CurrentPhase(DateOnly date)
        {
            // The phases are ordered by number; on a day where two windows overlap the later phase has already started.
            foreach (var phase in _phases.Reverse())
            {
                if (date >= phase.Start && date <= phase.End)
                {
                    return phase.No;
                }
            }

            return null;
        }
    }
}
