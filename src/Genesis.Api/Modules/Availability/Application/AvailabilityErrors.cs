using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Availability.Public;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Availability.Application;

/// <summary>
/// Translates the database's refusals of Availability writes to problem codes, so a constraint violation never surfaces as a
/// 500 and never names a constraint or a table. Anything not listed stays unexpected and is rethrown by the caller.
/// </summary>
internal static class AvailabilityErrors
{
    /// <summary>The name of the unique index on the lower-cased e-mail address.</summary>
    public const string EmailIndex = "teacher_email_uk";

    private const string UniqueViolation = "23505";
    private const string CheckViolation = "23514";
    private const string ForeignKeyViolation = "23503";
    private const string InvalidText = "22P02";

    /// <summary>The failure for <paramref name="exception"/>, or null when it is not one the Availability tables report.</summary>
    public static AvailabilityResult<T>? Translate<T>(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        if (exception is DbUpdateConcurrencyException)
        {
            return AvailabilityResult.Failed<T>(
                StatusCodes.Status412PreconditionFailed,
                ErrorCodes.PreconditionFailed,
                "The resource changed since it was read; fetch it again and retry.");
        }

        var postgres = PostgresErrors.Unwrap(exception);
        if (postgres is null)
        {
            return null;
        }

        return postgres.SqlState switch
        {
            // A concurrent create of the same address: nothing was read with a tag, so the request is simply retried.
            UniqueViolation when postgres.ConstraintName is EmailIndex =>
                Conflict<T>(ErrorCodes.AvailabilityTeacherBusy, "The teacher is being created by another request; try again."),
            // Another request changed the affiliations read with the tag.
            UniqueViolation when postgres.ConstraintName is "teacher_faculty_assignment_pk" =>
                AvailabilityResult.Failed<T>(
                    StatusCodes.Status412PreconditionFailed, ErrorCodes.PreconditionFailed, "The teacher was changed by another request; fetch it again and retry."),
            CheckViolation when postgres.ConstraintName is "semester_archived" =>
                Conflict<T>(ErrorCodes.CalendarSemesterArchived, "The semester is archived and no longer accepts changes."),
            CheckViolation when postgres.TableName is "teacher" or "teacher_faculty_assignment" or "teacher_availability" =>
                Invalid<T>("The request violates a rule of the teacher data."),
            ForeignKeyViolation => ForeignKey<T>(postgres.ConstraintName),
            InvalidText => Invalid<T>("A value is outside what the teacher data can hold."),
            PostgresErrors.LockNotAvailable or PostgresErrors.DeadlockDetected =>
                Conflict<T>(ErrorCodes.AvailabilityTeacherBusy, "The teacher data is being changed by another request; try again."),
            _ => null,
        };
    }

    private static AvailabilityResult<T> ForeignKey<T>(string? constraint)
    {
        var (field, message) = constraint switch
        {
            "teacher_primary_faculty_fk" or "teacher_faculty_assignment_faculty_fk" => ("facultyId", "The faculty does not exist."),
            "teacher_department_fk" => ("departmentId", "The department does not exist."),
            "teacher_availability_semester_fk" => ("semester", "The semester does not exist."),
            _ => (null, null),
        };

        return field is null
            ? Invalid<T>("The request refers to a row that does not exist.")
            : AvailabilityResult.Failed<T>(
                StatusCodes.Status422UnprocessableEntity,
                ErrorCodes.ValidationFailed,
                "The request refers to a row that does not exist.",
                new Dictionary<string, string[]> { [field] = [message!] });
    }

    private static AvailabilityResult<T> Conflict<T>(string code, string detail) =>
        AvailabilityResult.Failed<T>(StatusCodes.Status409Conflict, code, detail);

    private static AvailabilityResult<T> Invalid<T>(string detail) =>
        AvailabilityResult.Failed<T>(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ValidationFailed, detail);
}
