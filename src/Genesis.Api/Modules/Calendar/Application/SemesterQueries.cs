using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Calendar.Domain;
using Genesis.Api.Modules.Calendar.Persistence;
using Genesis.Api.Modules.Calendar.Public;
using Genesis.Contracts.Calendar;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Calendar.Application;

/// <summary>A semester with the row version its entity tag is made from.</summary>
/// <param name="Semester">The semester.</param>
/// <param name="Version">The row version (<c>xmin</c>).</param>
internal sealed record SemesterView(SemesterDto Semester, uint Version);

/// <summary>Reads of semesters and their teaching weeks; every read goes through the one visibility rule of <see cref="CalendarAccess"/>.</summary>
internal sealed class SemesterQueries(IUnitOfWork unitOfWork, ICallerContext caller, CalendarAccess access)
{
    private static readonly string[] Statuses = [SemesterStatus.Setup, SemesterStatus.Planning, SemesterStatus.Teaching, SemesterStatus.Archived];

    /// <summary>The semesters the caller may see, oldest first, optionally of one academic year or one status.</summary>
    public async Task<CalendarResult<IReadOnlyList<SemesterDto>>> ListAsync(Guid? academicYearId, string? status, CancellationToken ct)
    {
        if (status is not null && !Statuses.Contains(status, StringComparer.Ordinal))
        {
            return CalendarResult<IReadOnlyList<SemesterDto>>.Failed(
                StatusCodes.Status422UnprocessableEntity,
                ErrorCodes.ValidationFailed,
                "The status filter is not valid.",
                new Dictionary<string, string[]> { ["status"] = ["Use one of setup, planning, teaching or archived."] });
        }

        var canSeeSetup = await access.CanSeeSetupAsync(ct);
        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await using var db = scope.CreateDbContext<CalendarDbContext>();

        var query = db.Semesters.AsNoTracking();
        if (academicYearId is { } year)
        {
            query = query.Where(s => s.AcademicYearId == year);
        }

        if (status is not null)
        {
            query = query.Where(s => s.Status == status);
        }

        if (!canSeeSetup)
        {
            query = query.Where(s => s.Status != SemesterStatus.Setup);
        }

        var rows = await query
            .OrderBy(s => s.StartDate)
            .ThenBy(s => s.Number)
            .Select(s => new { Semester = s, WeekCount = db.TeachingWeeks.Count(w => w.SemesterId == s.Id) })
            .ToListAsync(ct);

        return CalendarResult<IReadOnlyList<SemesterDto>>.Success([.. rows.Select(row => ToDto(row.Semester, row.WeekCount))]);
    }

    /// <summary>One semester, or 404 when it does not exist or is invisible to the caller.</summary>
    public async Task<CalendarResult<SemesterView>> GetAsync(Guid id, CancellationToken ct)
    {
        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        return await GetAsync(scope, id, ct);
    }

    /// <summary>One semester read in the caller's transaction, or 404 when it does not exist or is invisible to the caller.</summary>
    public async Task<CalendarResult<SemesterView>> GetAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<CalendarDbContext>();

        var loaded = await access.LoadVisibleSemesterAsync(db, id, forWrite: false, ct);
        if (!loaded.IsSuccess)
        {
            return loaded.FailureAs<SemesterView>();
        }

        var semester = loaded.Value;
        var weekCount = await db.TeachingWeeks.CountAsync(w => w.SemesterId == id, ct);
        return CalendarResult<SemesterView>.Success(new SemesterView(ToDto(semester, weekCount), semester.Version));
    }

    /// <summary>The teaching weeks of a semester with their stored parity and collection entity tag, or 404 when the semester is invisible.</summary>
    public async Task<CalendarResult<WeeksView>> WeeksAsync(Guid id, CancellationToken ct)
    {
        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await using var db = scope.CreateDbContext<CalendarDbContext>();

        var loaded = await access.LoadVisibleSemesterAsync(db, id, forWrite: false, ct);
        if (!loaded.IsSuccess)
        {
            return loaded.FailureAs<WeeksView>();
        }

        var weeks = await db.TeachingWeeks.AsNoTracking()
            .Where(w => w.SemesterId == id)
            .OrderBy(w => w.WeekNo)
            .ToListAsync(ct);
        return CalendarResult<WeeksView>.Success(
            new WeeksView([.. weeks.Select(w => new TeachingWeekDto(w.WeekNo, w.Monday, w.Parity ?? string.Empty))], TeachingWeeksUpdate.CollectionTag(id, weeks)));
    }

    /// <summary>The summary other modules use, or null when the semester does not exist or is invisible to the caller.</summary>
    public async Task<SemesterSummary?> FindSummaryAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct)
    {
        var result = await GetAsync(scope, id, ct);
        if (!result.IsSuccess)
        {
            return result.Failure.Status == StatusCodes.Status404NotFound ? null : throw new InvalidOperationException("The semester lookup failed.");
        }

        var dto = result.Value.Semester;
        return new SemesterSummary(dto.Id, dto.Number, dto.StartDate, dto.EndDate, dto.Status, dto.WeekCount);
    }

    public static SemesterDto ToDto(Semester semester, int weekCount) =>
        new(semester.Id, semester.AcademicYearId, semester.Number, semester.StartDate, semester.EndDate, semester.Status, weekCount);
}
