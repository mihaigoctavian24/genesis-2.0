using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Calendar.Application;

/// <summary>
/// Translates the database's refusals of Calendar writes to problem codes, so a constraint violation never surfaces as a 500.
/// Anything not listed stays unexpected and is rethrown by the caller.
/// </summary>
internal static class CalendarErrors
{
    private const string UniqueViolation = "23505";
    private const string CheckViolation = "23514";
    private const string ForeignKeyViolation = "23503";
    private const string ExclusionViolation = "23P01";
    private const string SemesterOverlapConstraint = "semester_no_overlap";
    private const string ArchivedConstraint = "semester_archived";
    private const string OfferingPeriodForeignKey = "course_offering_period_fk";
    private const string PeriodInUseConstraint = "delivery_period_in_use";

    private static readonly HashSet<string> CalendarTables = new(StringComparer.Ordinal)
    {
        "academic_year", "semester", "teaching_week", "delivery_period", "calendar_exception", "planning_phase", "time_grid",
    };

    private static readonly string[] CalendarTablePrefixes =
    [
        "academic_year_", "semester_", "teaching_week_", "delivery_period_", "calendar_exception_", "planning_phase_", "time_grid_",
    ];

    /// <summary>The failure for <paramref name="exception"/>, or null when it is not one the Calendar tables report.</summary>
    public static CalendarResult<T>? Translate<T>(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        // A row version changed under a write: a writer that does not take the semester lock (a migration, manual SQL)
        // got there between the load and the save. It is the same stale state as a stale If-Match.
        if (exception is DbUpdateConcurrencyException)
        {
            return CalendarResult<T>.Failed(
                StatusCodes.Status412PreconditionFailed,
                ErrorCodes.PreconditionFailed,
                "The resource changed since it was read; fetch it again and retry.");
        }

        var postgres = PostgresErrors.Unwrap(exception);
        if (postgres is null)
        {
            return null;
        }

        var constraint = postgres.ConstraintName;
        return postgres.SqlState switch
        {
            UniqueViolation => constraint switch
            {
                "academic_year_label_uk" => Conflict<T>(ErrorCodes.CalendarAcademicYearLabelTaken, "An academic year with this label already exists."),
                "semester_year_number_uk" => Conflict<T>(ErrorCodes.CalendarSemesterAlreadyExists, "The academic year already has a semester with this number."),
                "time_grid_name_uk" => Conflict<T>(ErrorCodes.CalendarTimeGridNameTaken, "A time grid with this name already exists."),
                "calendar_exception_day_uk" => Conflict<T>(ErrorCodes.CalendarExceptionAlreadyExists, "A calendar exception already exists for this day."),
                "delivery_period_code_uk" => Invalid<T>("Two delivery periods of the semester cannot share a code."),
                "teaching_week_monday_uk" => Invalid<T>("Two teaching weeks of the semester cannot start on the same Monday."),
                _ => null,
            },
            ExclusionViolation when constraint == SemesterOverlapConstraint =>
                Conflict<T>(ErrorCodes.CalendarSemesterOverlaps, "The semester overlaps another semester of the same academic year."),
            CheckViolation when constraint == ArchivedConstraint =>
                Conflict<T>(ErrorCodes.CalendarSemesterArchived, "The semester is archived and no longer accepts changes."),
            CheckViolation when constraint == PeriodInUseConstraint =>
                Conflict<T>(ErrorCodes.CalendarDeliveryPeriodInUse, "The delivery period is used by course offerings and cannot lose weeks."),
            CheckViolation when IsCalendarConstraint(constraint) => Invalid<T>("The request violates a rule of the academic calendar."),
            ForeignKeyViolation when constraint == OfferingPeriodForeignKey =>
                Conflict<T>(ErrorCodes.CalendarDeliveryPeriodInUse, "The delivery period is still used by course offerings."),
            // The error names the referencing table on both sides of a foreign key. Calendar writes only insert or update
            // calendar rows, so a referencing table outside the calendar means a calendar row being deleted or re-keyed is
            // still used elsewhere, not that the request named a missing row.
            ForeignKeyViolation when postgres.TableName is { } table && !CalendarTables.Contains(table) =>
                Conflict<T>(ErrorCodes.CalendarStillReferenced, "The calendar data is still referenced by other records and cannot be removed or changed."),
            ForeignKeyViolation => Invalid<T>("The request refers to a row that does not exist."),
            PostgresErrors.LockNotAvailable or PostgresErrors.DeadlockDetected =>
                Conflict<T>(ErrorCodes.CalendarSemesterBusy, "The semester is being changed by another request; try again."),
            _ => null,
        };
    }

    private static bool IsCalendarConstraint(string? constraint) =>
        constraint is not null && CalendarTablePrefixes.Any(prefix => constraint.StartsWith(prefix, StringComparison.Ordinal));

    private static CalendarResult<T> Conflict<T>(string code, string detail) =>
        CalendarResult<T>.Failed(StatusCodes.Status409Conflict, code, detail);

    private static CalendarResult<T> Invalid<T>(string detail) =>
        CalendarResult<T>.Failed(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ValidationFailed, detail);
}
