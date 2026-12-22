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
                "course_offering_course_uk" => Conflict<T>(ErrorCodes.AcademicOfferingDuplicate, "The course is already offered in this semester."),
                // Two writers raced past the same entity tag: optimistic concurrency, as a stale If-Match would be.
                "offering_component_activity_uk" or "component_section_label_uk" or "meeting_series_ordinal_uk"
                    or "section_group_pk" or "section_teacher_pk" or "offering_audience_pk" =>
                    AcademicResult.Failed<T>(
                        StatusCodes.Status412PreconditionFailed,
                        ErrorCodes.PreconditionFailed,
                        "The offering was changed by another request; fetch it again and retry."),
                _ => null,
            },
            CheckViolation when postgres.ConstraintName is "student_group_parent_uncommitted" =>
                Conflict<T>(ErrorCodes.AcademicGroupHasCommitments, "The group has bookings and cannot get children; move its bookings to the new groups first."),
            // Raised by the offering's period guard when a new delivery period leaves a placement of its series outside it.
            CheckViolation when postgres.ConstraintName is "placement_mask_in_period" =>
                Conflict<T>(ErrorCodes.AcademicSeriesRegenerationConflict, "mask_outside_period: a placement of the series has weeks outside the delivery period."),
            // Raised by the series guard when a regenerated series would no longer hold the weeks or the length of a placement.
            CheckViolation when postgres.ConstraintName is "placement_fits_series" =>
                Conflict<T>(ErrorCodes.AcademicSeriesRegenerationConflict, "placement_misfit: a placement of the series no longer fits its weeks or its length."),
            CheckViolation when postgres.TableName is "faculty" or "department" or "program" or "student_group" or "course"
                or "course_offering" or "offering_component" or "component_section" or "section_group" or "meeting_series" or "offering_audience" =>
                Invalid<T>("The request violates a rule of the academic data."),
            ForeignKeyViolation when deleting && postgres.TableName is not null =>
                Conflict<T>(ErrorCodes.AcademicGroupHasCommitments, "The group is used by bookings, sections, offerings or students and cannot be deleted."),
            ForeignKeyViolation when postgres.TableName is "placement" or "session_occurrence" or "reconciliation_item" =>
                Conflict<T>(ErrorCodes.AcademicSeriesRegenerationConflict, "A meeting series is used by placements or scheduled sessions and cannot be removed."),
            ForeignKeyViolation => ForeignKey<T>(postgres.ConstraintName),
            InvalidText or NumericOutOfRange => Invalid<T>("A value is outside what the academic data can hold."),
            PostgresErrors.LockNotAvailable or PostgresErrors.DeadlockDetected =>
                Conflict<T>(ErrorCodes.AcademicOfferingBusy, "The academic data is being changed by another request; try again."),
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
            "course_offering_course_fk" => ("courseId", "The course does not exist."),
            "course_offering_semester_fk" => ("semesterId", "The semester does not exist."),
            "course_offering_period_fk" => ("deliveryPeriodId", "The delivery period does not exist in the semester."),
            "course_offering_faculty_fk" => ("initiatingFacultyId", "The faculty does not exist."),
            "section_group_group_fk" or "offering_audience_group_fk" => ("groupId", "The student group does not exist."),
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
