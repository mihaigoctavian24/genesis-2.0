using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Npgsql;

namespace Genesis.Api.Modules.Calendar.Application;

/// <summary>
/// The first step of every write to an existing semester: take the semester lock, then, for a structural write, refuse
/// when any faculty has a published or superseded timetable in it. The lock is the one the publication takes (ADR-0014),
/// so a structural write and a publication never interleave, and the entity-tag comparison that follows is race-free.
/// </summary>
internal static class StructuralGuard
{
    private const string PublishedSql = "SELECT genesis.semester_has_published_timetable($1)";

    /// <summary>
    /// Takes the semester lock on <paramref name="scope"/> and, when <paramref name="structural"/>, checks for published
    /// timetables. Answers 409 <c>calendar.semester_busy</c> when the lock wait runs past the lock timeout and 409
    /// <c>calendar.semester.has_published_timetables</c> when the structure is frozen.
    /// </summary>
    public static async Task<CalendarResult<bool>> LockAndCheckAsync(IUnitOfWorkScope scope, Guid semesterId, bool structural, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        try
        {
            await SemesterLock.AcquireAsync(scope, semesterId, ct);
            if (!structural)
            {
                return CalendarResult<bool>.Success(true);
            }

            await using var command = new NpgsqlCommand(PublishedSql, scope.Connection, scope.Transaction);
            command.Parameters.Add(new NpgsqlParameter { Value = semesterId });
            var published = await command.ExecuteScalarAsync(ct) is true;
            return published
                ? CalendarResult<bool>.Failed(
                    StatusCodes.Status409Conflict,
                    ErrorCodes.CalendarSemesterHasPublishedTimetables,
                    "A timetable of this semester is published, so its calendar structure can no longer change.")
                : CalendarResult<bool>.Success(true);
        }
        catch (Exception exception) when (exception is not OperationCanceledException && CalendarErrors.Translate<bool>(exception) is { } failure)
        {
            return failure;
        }
    }
}
