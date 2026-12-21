using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Calendar.Domain;
using Genesis.Api.Modules.Calendar.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Calendar.Application;

/// <summary>
/// The one visibility rule of the Calendar module: a semester in <c>setup</c> exists only for the general secretariat and
/// administrators; everyone else sees it neither in lists nor by id, so its existence is not disclosed.
/// </summary>
internal sealed class CalendarAccess(ICallerContext caller)
{
    private static readonly string[] SetupRoles = [AppRoles.GeneralSecretariat, AppRoles.Admin];

    /// <summary>Whether the caller may see semesters in <c>setup</c>.</summary>
    public Task<bool> CanSeeSetupAsync(CancellationToken ct) => caller.IsInAnyRoleAsync(SetupRoles, ct);

    /// <summary>
    /// Loads the semester, or answers 404 when it does not exist or is a <c>setup</c> semester the caller may not see. With
    /// <paramref name="forWrite"/> the entity is tracked and an archived semester answers 409.
    /// </summary>
    public async Task<CalendarResult<Semester>> LoadVisibleSemesterAsync(CalendarDbContext db, Guid id, bool forWrite, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);

        var query = forWrite ? db.Semesters : db.Semesters.AsNoTracking();
        var semester = await query.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (semester is null || (semester.Status == SemesterStatus.Setup && !await CanSeeSetupAsync(ct)))
        {
            return NotFound();
        }

        return forWrite && semester.Status == SemesterStatus.Archived
            ? CalendarResult<Semester>.Failed(
                StatusCodes.Status409Conflict,
                ErrorCodes.CalendarSemesterArchived,
                "The semester is archived and no longer accepts changes.")
            : CalendarResult<Semester>.Success(semester);
    }

    private static CalendarResult<Semester> NotFound() =>
        CalendarResult<Semester>.Failed(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The semester does not exist.");
}
