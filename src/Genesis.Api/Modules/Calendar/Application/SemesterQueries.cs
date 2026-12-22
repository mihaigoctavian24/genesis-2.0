using System.Globalization;
using Genesis.Api.Infrastructure.Http;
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

/// <summary>The semesters of a list with the entity tag of the collection.</summary>
/// <param name="Semesters">The semesters, oldest first.</param>
/// <param name="ETag">The collection entity tag over the filters, the visibility class and the semesters.</param>
internal sealed record SemestersView(IReadOnlyList<SemesterDto> Semesters, string ETag);

/// <summary>Reads of semesters and their teaching weeks; every read goes through the one visibility rule of <see cref="CalendarAccess"/>.</summary>
internal sealed class SemesterQueries(CalendarAccess access, CalendarRowsCache rows)
{
    private static readonly string[] Statuses = [SemesterStatus.Setup, SemesterStatus.Planning, SemesterStatus.Teaching, SemesterStatus.Archived];

    /// <summary>The semesters the caller may see, oldest first, optionally of one academic year or one status.</summary>
    public async Task<CalendarResult<SemestersView>> ListAsync(Guid? academicYearId, string? status, CancellationToken ct)
    {
        if (status is not null && !Statuses.Contains(status, StringComparer.Ordinal))
        {
            return CalendarResult<SemestersView>.Failed(
                StatusCodes.Status422UnprocessableEntity,
                ErrorCodes.ValidationFailed,
                "The status filter is not valid.",
                new Dictionary<string, string[]> { ["status"] = ["Use one of setup, planning, teaching or archived."] });
        }

        var canSeeSetup = await access.CanSeeSetupAsync(ct);
        var selected = (await rows.SemestersAsync(ct))
            .Where(row => (academicYearId is not { } year || row.Semester.AcademicYearId == year)
                          && (status is null || row.Semester.Status == status)
                          && (canSeeSetup || row.Semester.Status != SemesterStatus.Setup))
            .ToList();

        // The week count is part of a semester's body but not of its row version, so it goes into the tag with the id.
        var scope = string.Create(CultureInfo.InvariantCulture, $"semesters:{academicYearId?.ToString("N") ?? "-"}:{status ?? "-"}:{(canSeeSetup ? "setup" : "open")}");
        return CalendarResult<SemestersView>.Success(new SemestersView(
            [.. selected.Select(row => row.Semester)],
            ConcurrencyHeaders.ForCollection(scope, selected.Select(row => (string.Create(CultureInfo.InvariantCulture, $"{row.Semester.Id:N}:{row.Semester.WeekCount}"), row.Version)))));
    }

    /// <summary>One semester, or 404 when it does not exist or is invisible to the caller.</summary>
    public async Task<CalendarResult<SemesterView>> GetAsync(Guid id, CancellationToken ct)
    {
        var visible = await access.VisibleRowsAsync(rows, id, ct);
        return visible.IsSuccess
            ? CalendarResult<SemesterView>.Success(new SemesterView(visible.Value.Semester, visible.Value.Version))
            : visible.FailureAs<SemesterView>();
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
        var visible = await access.VisibleRowsAsync(rows, id, ct);
        return visible.IsSuccess ? CalendarResult<WeeksView>.Success(visible.Value.Weeks) : visible.FailureAs<WeeksView>();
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
        return new SemesterSummary(dto.Id, dto.Number, dto.StartDate, dto.EndDate, dto.Status, dto.WeekCount, dto.AcademicYearId);
    }

    /// <summary>
    /// The semester that is not archived and contains <paramref name="today"/>, otherwise the next one that starts after it; null when
    /// there is none. A semester in <c>setup</c> is considered only for the callers who may see it.
    /// </summary>
    public async Task<SemesterSummary?> FindCurrentSummaryAsync(IUnitOfWorkScope scope, DateOnly today, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        var canSeeSetup = await access.CanSeeSetupAsync(ct);
        await using var db = scope.CreateDbContext<CalendarDbContext>();
        var open = await db.Semesters.AsNoTracking()
            .Where(s => s.Status != SemesterStatus.Archived && (canSeeSetup || s.Status != SemesterStatus.Setup))
            .OrderBy(s => s.StartDate)
            .ToListAsync(ct);
        var chosen = open.FirstOrDefault(s => s.StartDate <= today && today <= s.EndDate)
            ?? open.FirstOrDefault(s => s.StartDate > today);
        if (chosen is null)
        {
            return null;
        }

        var weekCount = await db.TeachingWeeks.CountAsync(w => w.SemesterId == chosen.Id, ct);
        return new SemesterSummary(chosen.Id, chosen.Number, chosen.StartDate, chosen.EndDate, chosen.Status, weekCount, chosen.AcademicYearId);
    }

    public static SemesterDto ToDto(Semester semester, int weekCount) =>
        new(semester.Id, semester.AcademicYearId, semester.Number, semester.StartDate, semester.EndDate, semester.Status, weekCount);
}
