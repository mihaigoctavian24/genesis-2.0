using System.Globalization;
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

/// <summary>The calendar exceptions of a semester with the entity tag of the collection.</summary>
/// <param name="Exceptions">The exceptions by day.</param>
/// <param name="ETag">The collection entity tag over the semester, the faculty filter and (exception id, row version).</param>
internal sealed record ExceptionsView(IReadOnlyList<CalendarExceptionDto> Exceptions, string ETag);

/// <summary>
/// Holidays, no-teaching days and make-up days of a semester, for the whole university or for one faculty. Not structural:
/// they stay allowed after publication, but every write is still serialised by the semester lock.
/// </summary>
internal sealed class CalendarExceptions(IUnitOfWork unitOfWork, ICallerContext caller, CalendarAccess access, ReferenceDataCache cache, CalendarRowsCache rows)
{
    private const int MaxNoteLength = 500;

    private static readonly string[] Kinds = [CalendarException.Holiday, CalendarException.NoTeaching, CalendarException.MakeupDay];

    /// <summary>The exceptions of a semester by day, with the collection entity tag; with <paramref name="facultyId"/> only the university-wide ones and that faculty's.</summary>
    public async Task<CalendarResult<ExceptionsView>> ListAsync(Guid semesterId, Guid? facultyId, CancellationToken ct)
    {
        var visible = await access.VisibleRowsAsync(rows, semesterId, ct);
        if (!visible.IsSuccess)
        {
            return visible.FailureAs<ExceptionsView>();
        }

        var selected = visible.Value.Exceptions
            .Where(e => facultyId is not { } faculty || e.Exception.FacultyId is null || e.Exception.FacultyId == faculty)
            .ToList();
        var scope = string.Create(CultureInfo.InvariantCulture, $"{semesterId:N}:exceptions:{facultyId?.ToString("N") ?? "all"}");
        return CalendarResult<ExceptionsView>.Success(new ExceptionsView(
            [.. selected.Select(e => e.Exception)],
            ConcurrencyHeaders.ForCollection(scope, selected.Select(e => (e.Exception.Id.ToString("N"), e.Version)))));
    }

    /// <summary>Adds an exception on a day that falls in a teaching week; a second one for the same day and scope is 409.</summary>
    public async Task<CalendarResult<CalendarExceptionDto>> CreateAsync(Guid semesterId, CalendarExceptionCreate? body, CancellationToken ct)
    {
        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);

        var locked = await StructuralGuard.LockAndCheckAsync(scope, semesterId, structural: false, ct);
        if (!locked.IsSuccess)
        {
            return locked.FailureAs<CalendarExceptionDto>();
        }

        await using var db = scope.CreateDbContext<CalendarDbContext>();
        try
        {
            var loaded = await access.LoadVisibleSemesterAsync(db, semesterId, forWrite: true, ct);
            if (!loaded.IsSuccess)
            {
                return loaded.FailureAs<CalendarExceptionDto>();
            }

            var checkedBody = ValidateBody(body);
            if (!checkedBody.IsSuccess)
            {
                return checkedBody.FailureAs<CalendarExceptionDto>();
            }

            var (create, note) = checkedBody.Value;
            var weeks = await db.TeachingWeeks.AsNoTracking().Where(w => w.SemesterId == semesterId).OrderBy(w => w.WeekNo).ToListAsync(ct);
            if (new SemesterWeeks([.. weeks.Select(w => new ProposedWeek(w.WeekNo, w.Monday))], loaded.Value.StartDate, loaded.Value.EndDate).WeekOf(create.Day) is null)
            {
                return CalendarResult<CalendarExceptionDto>.Failed(
                    StatusCodes.Status422UnprocessableEntity,
                    ErrorCodes.CalendarWeekOutsideSemester,
                    "The day is not in a teaching week of the semester.",
                    new Dictionary<string, string[]> { ["day"] = [string.Create(CultureInfo.InvariantCulture, $"{create.Day:yyyy-MM-dd} falls outside the teaching weeks.")] });
            }

            var exception = new CalendarException(semesterId, create.Day, create.Kind, create.FacultyId, note) { CreatedBy = context.UserId };
            db.CalendarExceptions.Add(exception);
            await db.SaveChangesAsync(ct);
            cache.InvalidateAfterCommit(scope, ReferenceTags.Calendar(semesterId));
            await scope.CommitAsync(ct);
            return CalendarResult<CalendarExceptionDto>.Success(ToDto(exception));
        }
        catch (Exception failure) when (failure is not OperationCanceledException && CalendarErrors.Translate<CalendarExceptionDto>(failure) is { } translated)
        {
            return translated;
        }
    }

    /// <summary>Removes an exception of the semester; an unknown id is 404.</summary>
    public async Task<CalendarResult<bool>> DeleteAsync(Guid semesterId, Guid exceptionId, CancellationToken ct)
    {
        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);

        var locked = await StructuralGuard.LockAndCheckAsync(scope, semesterId, structural: false, ct);
        if (!locked.IsSuccess)
        {
            return locked;
        }

        await using var db = scope.CreateDbContext<CalendarDbContext>();
        try
        {
            var loaded = await access.LoadVisibleSemesterAsync(db, semesterId, forWrite: true, ct);
            if (!loaded.IsSuccess)
            {
                return loaded.FailureAs<bool>();
            }

            var exception = await db.CalendarExceptions.FirstOrDefaultAsync(e => e.Id == exceptionId && e.SemesterId == semesterId, ct);
            if (exception is null)
            {
                return CalendarResult<bool>.Failed(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The calendar exception does not exist.");
            }

            db.CalendarExceptions.Remove(exception);
            await db.SaveChangesAsync(ct);
            cache.InvalidateAfterCommit(scope, ReferenceTags.Calendar(semesterId));
            await scope.CommitAsync(ct);
            return CalendarResult<bool>.Success(true);
        }
        catch (Exception failure) when (failure is not OperationCanceledException && CalendarErrors.Translate<bool>(failure) is { } translated)
        {
            return translated;
        }
    }

    public static CalendarExceptionDto ToDto(CalendarException exception) =>
        new(exception.Id, exception.Day, exception.Kind, exception.FacultyId, exception.Note);

    private static CalendarResult<(CalendarExceptionCreate Create, string? Note)> ValidateBody(CalendarExceptionCreate? body)
    {
        var errors = new Dictionary<string, string[]>();
        if (body is null)
        {
            errors["body"] = ["A calendar exception is required."];
        }
        else
        {
            if (!Kinds.Contains(body.Kind, StringComparer.Ordinal))
            {
                errors["kind"] = ["Use one of holiday, no_teaching or makeup_day."];
            }

            if (body.Note is { Length: > MaxNoteLength })
            {
                errors["note"] = [string.Create(CultureInfo.InvariantCulture, $"A note has at most {MaxNoteLength} characters.")];
            }
        }

        if (errors.Count > 0)
        {
            return CalendarResult<(CalendarExceptionCreate, string?)>.Failed(
                StatusCodes.Status422UnprocessableEntity, ErrorCodes.ValidationFailed, "The calendar exception is not valid.", errors);
        }

        var note = string.IsNullOrWhiteSpace(body!.Note) ? null : body.Note.Trim();
        return CalendarResult<(CalendarExceptionCreate, string?)>.Success((body, note));
    }
}
