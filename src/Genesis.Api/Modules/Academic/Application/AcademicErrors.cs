using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Academic.Public;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>
/// Translates the database's refusals of Academic writes to problem codes, so a constraint violation never surfaces as a 500
/// and never names a constraint or a table. Anything not listed stays unexpected and is rethrown by the caller.
/// </summary>
internal static class AcademicErrors
{
    private const string UniqueViolation = "23505";
    private const string CheckViolation = "23514";
    private const string ForeignKeyViolation = "23503";
    private const string InvalidText = "22P02";
    private const string NumericOutOfRange = "22003";

    /// <summary>
    /// The failure for <paramref name="exception"/>, or null when it is not one the Academic tables report. With
    /// <paramref name="deleting"/> a foreign-key refusal means a row elsewhere still refers to the deleted one.
    /// </summary>
    public static AcademicResult<T>? Translate<T>(Exception exception, bool deleting = false)
    {
        ArgumentNullException.ThrowIfNull(exception);

        if (exception is DbUpdateConcurrencyException)
        {
            return AcademicResult.Failed<T>(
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
            UniqueViolation => postgres.ConstraintName switch
            {
                "faculty_short_code_uk" => Conflict<T>(ErrorCodes.AcademicFacultyDuplicate, "A faculty with this short code already exists."),
                "department_code_uk" => Conflict<T>(ErrorCodes.AcademicDepartmentDuplicate, "A department with this code already exists."),
                "program_code_uk" => Conflict<T>(ErrorCodes.AcademicProgramDuplicate, "The faculty already has a program with this code."),
                "student_group_code_uk" => Conflict<T>(ErrorCodes.AcademicGroupDuplicate, "The program already has a group with this code in this academic year."),
                "course_code_uk" => Conflict<T>(ErrorCodes.AcademicCourseDuplicate, "The program already has a course with this code."),
                _ => null,
            },
            CheckViolation when postgres.ConstraintName is "student_group_parent_uncommitted" =>
                Conflict<T>(ErrorCodes.AcademicGroupHasCommitments, "The group has bookings and cannot get children; move its bookings to the new groups first."),
            CheckViolation when postgres.TableName is "faculty" or "department" or "program" or "student_group" or "course" =>
                Invalid<T>("The request violates a rule of the academic data."),
            ForeignKeyViolation when deleting && postgres.TableName is not null =>
                Conflict<T>(ErrorCodes.AcademicGroupHasCommitments, "The group is used by bookings, sections, offerings or students and cannot be deleted."),
            ForeignKeyViolation => ForeignKey<T>(postgres.ConstraintName),
            InvalidText or NumericOutOfRange => Invalid<T>("A value is outside what the academic data can hold."),
            PostgresErrors.LockNotAvailable or PostgresErrors.DeadlockDetected =>
                Conflict<T>(ErrorCodes.PreconditionFailed, "The academic data is being changed by another request; try again."),
            _ => null,
        };
    }

    private static AcademicResult<T> ForeignKey<T>(string? constraint)
    {
        var (field, message) = constraint switch
        {
            "faculty_home_building_fk" => ("homeBuildingId", "The building does not exist."),
            "department_home_faculty_fk" => ("homeFacultyId", "The faculty does not exist."),
            "program_faculty_fk" => ("facultyId", "The faculty does not exist."),
            "program_time_grid_fk" => ("timeGridId", "The time grid does not exist."),
            "student_group_program_fk" => ("programId", "The program does not exist."),
            "student_group_year_fk" => ("academicYearId", "The academic year does not exist."),
            "student_group_parent_fk" => ("parentId", "The parent group does not exist."),
            "course_owner_program_fk" => ("ownerProgramId", "The program does not exist."),
            "course_department_fk" => ("departmentId", "The department does not exist."),
            _ => (null, null),
        };

        return field is null
            ? Invalid<T>("The request refers to a row that does not exist.")
            : AcademicResult.Failed<T>(
                StatusCodes.Status422UnprocessableEntity,
                ErrorCodes.ValidationFailed,
                "The request refers to a row that does not exist.",
                new Dictionary<string, string[]> { [field] = [message!] });
    }

    private static AcademicResult<T> Conflict<T>(string code, string detail) =>
        AcademicResult.Failed<T>(StatusCodes.Status409Conflict, code, detail);

    private static AcademicResult<T> Invalid<T>(string detail) =>
        AcademicResult.Failed<T>(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ValidationFailed, detail);
}
