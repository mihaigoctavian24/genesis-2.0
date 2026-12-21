using Genesis.Api.Infrastructure.Caching;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Calendar.Domain;
using Genesis.Api.Modules.Calendar.Persistence;
using Genesis.Contracts.Calendar;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Calendar.Application;

/// <summary>A calendar exception with the row version its collection entity tag is made from.</summary>
/// <param name="Exception">The exception in its API form.</param>
/// <param name="Version">The row version (<c>xmin</c>).</param>
internal sealed record ExceptionRow(CalendarExceptionDto Exception, uint Version);

/// <summary>
/// Everything the reads of one semester answer from: the semester, its weeks, delivery periods, planning phases and
/// calendar exceptions, each with the entity tag it is served under. The content does not depend on the caller; whether the
/// caller may see the semester at all is decided after the read.
/// </summary>
/// <param name="Semester">The semester.</param>
/// <param name="Version">The semester's row version (<c>xmin</c>).</param>
/// <param name="Weeks">The teaching weeks with their collection tag.</param>
/// <param name="Periods">The delivery periods with their collection tag.</param>
/// <param name="Phases">The planning phases with their collection tag.</param>
/// <param name="Exceptions">Every calendar exception of the semester, by day.</param>
internal sealed record SemesterRows(
    SemesterDto Semester,
    uint Version,
    WeeksView Weeks,
    PeriodsView Periods,
    PhasesView Phases,
    IReadOnlyList<ExceptionRow> Exceptions);

/// <summary>An academic year and whether it has a semester past <c>setup</c>.</summary>
/// <param name="Year">The year.</param>
/// <param name="HasOpenSemester">True when at least one of its semesters is not in <c>setup</c>.</param>
internal sealed record AcademicYearRow(AcademicYearDto Year, bool HasOpenSemester);

/// <summary>A semester of the list with the row version its collection entity tag is made from.</summary>
/// <param name="Semester">The semester.</param>
/// <param name="Version">The row version (<c>xmin</c>).</param>
internal sealed record SemesterListRow(SemesterDto Semester, uint Version);

/// <summary>
/// The cached reads of the Calendar reference data (D-44): one entry per semester, one for the academic years, one for the
/// semester list and one for the time grids. A loader runs in a read-only unit of work of its own, under the policies of the
/// calendar tables that let every authenticated caller read, so the content is the same for everyone and the caller's
/// visibility rules are applied by the services that use it. Every write that changes these rows invalidates the matching
/// tags after its commit.
/// </summary>
internal sealed class CalendarRowsCache(ReferenceDataCache cache, CalendarReadScope readScope)
{
    /// <summary>The rows of a semester, or null when it does not exist. Visibility is the caller's to check.</summary>
    public async Task<SemesterRows?> SemesterAsync(Guid id, CancellationToken ct) =>
        await cache.GetAsync<SemesterRows>(
            $"ref:calendar:{id:N}:rows",
            [ReferenceTags.Calendar(id)],
            async token => await readScope.ReadAsync(scope => LoadSemesterAsync(scope, id, token), token),
            ct);

    /// <summary>Every academic year, newest first, each with whether it has a semester past setup.</summary>
    public async Task<IReadOnlyList<AcademicYearRow>> YearsAsync(CancellationToken ct) =>
        (await cache.GetAsync<AcademicYearRows>(
            "ref:calendar:years:list",
            [ReferenceTags.CalendarYears],
            async token => await readScope.ReadAsync(LoadYearsAsync, token),
            ct))!.Items;

    /// <summary>Every semester, oldest first, whatever its status.</summary>
    public async Task<IReadOnlyList<SemesterListRow>> SemestersAsync(CancellationToken ct) =>
        (await cache.GetAsync<SemesterListRows>(
            "ref:calendar:semesters:list",
            [ReferenceTags.CalendarYears],
            async token => await readScope.ReadAsync(LoadSemestersAsync, token),
            ct))!.Items;

    /// <summary>Every time grid by name, each with its entity tag.</summary>
    public async Task<IReadOnlyList<TimeGridView>> TimeGridsAsync(CancellationToken ct) =>
        (await cache.GetAsync<TimeGridRows>(
            "ref:time-grids:list",
            [ReferenceTags.TimeGrids],
            async token => await readScope.ReadAsync(LoadTimeGridsAsync, token),
            ct))!.Items;

    /// <summary>One time grid, or null when it does not exist.</summary>
    public async Task<TimeGridView?> TimeGridAsync(Guid id, CancellationToken ct) =>
        await cache.GetAsync<TimeGridView>(
            $"ref:time-grids:{id:N}",
            [ReferenceTags.TimeGrids],
            async token => await readScope.ReadAsync(scope => LoadTimeGridAsync(scope, id, token), token),
            ct);

    private static async Task<SemesterRows?> LoadSemesterAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct)
    {
        await using var db = scope.CreateDbContext<CalendarDbContext>();

        var semester = await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);
        if (semester is null)
        {
            return null;
        }

        var weeks = await TeachingWeeksUpdate.ReadAsync(db, id, ct);
        var periods = await DeliveryPeriodsUpdate.ReadAsync(db, id, ct);
        var phases = await PlanningPhases.ReadAsync(db, id, ct);
        var exceptions = await db.CalendarExceptions.AsNoTracking()
            .Where(e => e.SemesterId == id)
            .OrderBy(e => e.Day)
            .ThenBy(e => e.FacultyId)
            .ToListAsync(ct);

        return new SemesterRows(
            SemesterQueries.ToDto(semester, weeks.Weeks.Count),
            semester.Version,
            weeks,
            periods,
            phases,
            [.. exceptions.Select(e => new ExceptionRow(CalendarExceptions.ToDto(e), e.Version))]);
    }

    private static async Task<AcademicYearRows> LoadYearsAsync(IUnitOfWorkScope scope)
    {
        await using var db = scope.CreateDbContext<CalendarDbContext>();

        var years = await db.AcademicYears.AsNoTracking()
            .OrderByDescending(y => y.StartDate)
            .ThenBy(y => y.Label)
            .Select(y => new
            {
                Year = y,
                HasOpenSemester = db.Semesters.Any(s => s.AcademicYearId == y.Id && s.Status != SemesterStatus.Setup),
            })
            .ToListAsync();
        return new AcademicYearRows([.. years.Select(y => new AcademicYearRow(AcademicYearService.ToDto(y.Year), y.HasOpenSemester))]);
    }

    private static async Task<SemesterListRows> LoadSemestersAsync(IUnitOfWorkScope scope)
    {
        await using var db = scope.CreateDbContext<CalendarDbContext>();

        var rows = await db.Semesters.AsNoTracking()
            .OrderBy(s => s.StartDate)
            .ThenBy(s => s.Number)
            .Select(s => new { Semester = s, WeekCount = db.TeachingWeeks.Count(w => w.SemesterId == s.Id) })
            .ToListAsync();
        return new SemesterListRows([.. rows.Select(row => new SemesterListRow(SemesterQueries.ToDto(row.Semester, row.WeekCount), row.Semester.Version))]);
    }

    private static async Task<TimeGridRows> LoadTimeGridsAsync(IUnitOfWorkScope scope)
    {
        await using var db = scope.CreateDbContext<CalendarDbContext>();

        var rows = await db.TimeGrids.AsNoTracking().OrderBy(g => g.Name).ToListAsync();
        return new TimeGridRows([.. rows.Select(TimeGrids.ToView)]);
    }

    private static async Task<TimeGridView?> LoadTimeGridAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct)
    {
        await using var db = scope.CreateDbContext<CalendarDbContext>();

        var grid = await db.TimeGrids.AsNoTracking().FirstOrDefaultAsync(g => g.Id == id, ct);
        return grid is null ? null : TimeGrids.ToView(grid);
    }

    // A cached value is a reference type, so each list is wrapped.
    internal sealed record AcademicYearRows(IReadOnlyList<AcademicYearRow> Items);

    internal sealed record SemesterListRows(IReadOnlyList<SemesterListRow> Items);

    internal sealed record TimeGridRows(IReadOnlyList<TimeGridView> Items);
}
