using System.Globalization;
using System.Text.RegularExpressions;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Caching;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Calendar.Domain;
using Genesis.Api.Modules.Calendar.Persistence;
using Genesis.Contracts.Calendar;
using Genesis.Scheduling.Calendar;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Calendar.Application;

/// <summary>A changed semester with the entity tag of its new version.</summary>
/// <param name="Semester">The semester after the change.</param>
/// <param name="ETag">Its entity tag.</param>
internal sealed record UpdatedSemester(SemesterDto Semester, string ETag);

/// <summary>
/// <c>PATCH /semesters/{id}</c>: opens a semester for planning and moves its first or last day. Entering teaching is not
/// available here; the date-driven <see cref="SemesterLifecycle"/> does it.
/// </summary>
internal sealed partial class SemesterUpdate(IUnitOfWork unitOfWork, ICallerContext caller, CalendarAccess access, ReferenceDataCache cache)
{
    private static readonly string[] Statuses = [SemesterStatus.Setup, SemesterStatus.Planning, SemesterStatus.Teaching, SemesterStatus.Archived];

    /// <summary>
    /// Applies the patch under the semester lock. Order of refusals: lock wait (409 busy), unknown or invisible (404), archived
    /// (409), missing or stale <c>If-Match</c> (428, 412), then the patch itself (422, 409 invalid transition, 409 dates
    /// overlapping another semester of the year).
    /// </summary>
    public async Task<CalendarResult<UpdatedSemester>> PatchAsync(Guid id, SemesterPatch patch, HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(patch);
        ArgumentNullException.ThrowIfNull(request);

        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);

        var locked = await StructuralGuard.LockAndCheckAsync(scope, id, structural: false, ct);
        if (!locked.IsSuccess)
        {
            return locked.FailureAs<UpdatedSemester>();
        }

        await using var db = scope.CreateDbContext<CalendarDbContext>();
        try
        {
            var loaded = await access.LoadVisibleSemesterAsync(db, id, forWrite: true, ct);
            if (!loaded.IsSuccess)
            {
                return loaded.FailureAs<UpdatedSemester>();
            }

            var semester = loaded.Value;
            if (Preconditions.Check(request, ConcurrencyHeaders.ForRow(semester.Id, semester.Version)) is { } refused)
            {
                return CalendarResult<UpdatedSemester>.Failed(refused);
            }

            var change = await ApplyAsync(db, semester, patch, ct);
            if (!change.IsSuccess)
            {
                return change.FailureAs<UpdatedSemester>();
            }

            await db.SaveChangesAsync(ct);
            var weekCount = await db.TeachingWeeks.CountAsync(w => w.SemesterId == id, ct);
            cache.InvalidateAfterCommit(scope, ReferenceTags.Calendar(id), ReferenceTags.CalendarYears);
            await scope.CommitAsync(ct);
            return CalendarResult<UpdatedSemester>.Success(
                new UpdatedSemester(SemesterQueries.ToDto(semester, weekCount), ConcurrencyHeaders.ForRow(semester.Id, semester.Version)));
        }
        catch (Exception exception) when (exception is not OperationCanceledException && CalendarErrors.Translate<UpdatedSemester>(exception) is { } failure)
        {
            return failure;
        }
    }

    private static async Task<CalendarResult<bool>> ApplyAsync(CalendarDbContext db, Semester semester, SemesterPatch patch, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();

        if (patch.Status is { } status && status != semester.Status)
        {
            if (!Statuses.Contains(status, StringComparer.Ordinal))
            {
                errors["status"] = ["Use one of setup, planning, teaching or archived."];
            }
            else if (!(semester.Status == SemesterStatus.Setup && status == SemesterStatus.Planning))
            {
                return CalendarResult<bool>.Failed(
                    StatusCodes.Status409Conflict,
                    ErrorCodes.CalendarSemesterInvalidTransition,
                    $"A semester cannot go from {semester.Status} to {status} through this request; only setup to planning is allowed here.");
            }
        }

        var start = patch.StartDate ?? semester.StartDate;
        var end = patch.EndDate ?? semester.EndDate;
        var datesChanged = start != semester.StartDate || end != semester.EndDate;
        if (datesChanged)
        {
            await ValidateDatesAsync(db, semester, start, end, patch, errors, ct);
        }

        if (errors.Count > 0)
        {
            return CalendarResult<bool>.Failed(
                StatusCodes.Status422UnprocessableEntity,
                ErrorCodes.ValidationFailed,
                "The semester change is not valid.",
                errors);
        }

        if (datesChanged && await SemesterSetup.FindOverlapAsync(db, semester.AcademicYearId, semester.Id, semester.Number, start, end, ct) is { } other)
        {
            return SemesterSetup.Overlap<bool>(other);
        }

        if (patch.Status is { } requested && requested == SemesterStatus.Planning && semester.Status == SemesterStatus.Setup)
        {
            semester.Status = SemesterStatus.Planning;
        }

        semester.StartDate = start;
        semester.EndDate = end;
        return CalendarResult<bool>.Success(true);
    }

    private static async Task ValidateDatesAsync(
        CalendarDbContext db,
        Semester semester,
        DateOnly start,
        DateOnly end,
        SemesterPatch patch,
        Dictionary<string, string[]> errors,
        CancellationToken ct)
    {
        var field = patch.StartDate is not null && start != semester.StartDate ? "startDate" : "endDate";
        if (end <= start)
        {
            errors["endDate"] = ["The semester must end after it starts."];
            return;
        }

        if (start < SemesterSetup.EarliestDate || end > SemesterSetup.LatestDate)
        {
            errors[field] = [string.Create(CultureInfo.InvariantCulture, $"Semester dates must lie between {SemesterSetup.EarliestDate:yyyy-MM-dd} and {SemesterSetup.LatestDate:yyyy-MM-dd}.")];
            return;
        }

        var year = await db.AcademicYears.AsNoTracking().FirstAsync(y => y.Id == semester.AcademicYearId, ct);
        if (start < year.StartDate || end > year.EndDate)
        {
            errors[field] = ["The semester must lie inside its academic year."];
            return;
        }

        var mondays = await db.TeachingWeeks.AsNoTracking()
            .Where(w => w.SemesterId == semester.Id)
            .OrderBy(w => w.WeekNo)
            .Select(w => w.Monday)
            .ToListAsync(ct);

        // The same predicate as replacing the weeks (D-20): every teaching week must still touch the semester.
        foreach (var message in SemesterWeeks.ValidateMondays(mondays, start, end))
        {
            var named = WeekLabel().Replace(message, match => string.Create(CultureInfo.InvariantCulture, $"week {int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) + 1}"));
            errors[field] = [.. errors.GetValueOrDefault(field) ?? [], named];
        }
    }

    [GeneratedRegex(@"mondays\[(\d+)\]")]
    private static partial Regex WeekLabel();
}
