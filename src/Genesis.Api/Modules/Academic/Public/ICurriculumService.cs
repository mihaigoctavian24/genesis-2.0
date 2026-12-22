using Genesis.Api.Infrastructure.Persistence;
using Genesis.Contracts.Academic;

namespace Genesis.Api.Modules.Academic.Public;

/// <summary>
/// The curriculum for the other modules (P05 §6.1): courses, and the programmes and departments an import resolves them
/// against. Every method works inside the caller's transaction and row-level-security context and never opens a unit of work
/// of its own; the endpoints and the import apply the same validators through it. Writes check that the caller may manage
/// the programme's faculty and are not committed: the caller commits its unit of work.
/// </summary>
public interface ICurriculumService
{
    /// <summary>The course with this code in the programme's curriculum, or null.</summary>
    Task<CourseInfo?> FindCourseAsync(IUnitOfWorkScope scope, Guid programId, string code, CancellationToken ct);

    /// <summary>Adds a course after the same validation as <c>POST /courses</c>.</summary>
    Task<AcademicResult<CourseInfo>> CreateCourseAsync(IUnitOfWorkScope scope, CourseCreate create, CancellationToken ct);

    /// <summary>
    /// Changes a course after the same validation as <c>PATCH /courses/{id}</c>. When <paramref name="precondition"/> is given it is
    /// called with the course's current entity tag and may refuse the change.
    /// </summary>
    Task<AcademicResult<CourseInfo>> UpdateCourseAsync(
        IUnitOfWorkScope scope,
        Guid id,
        CoursePatch patch,
        CancellationToken ct,
        Func<string, AcademicFailure?>? precondition = null);

    /// <summary>The programme with this identifier, or null.</summary>
    Task<ProgramInfo?> FindProgramAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct);

    /// <summary>The faculty with this identifier, or null.</summary>
    Task<FacultyInfo?> FindFacultyAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct);

    /// <summary>The active faculties by short code.</summary>
    Task<IReadOnlyList<FacultyInfo>> ListActiveFacultiesAsync(IUnitOfWorkScope scope, CancellationToken ct);

    /// <summary>The faculty with this short code, or null.</summary>
    Task<FacultyInfo?> FindFacultyByCodeAsync(IUnitOfWorkScope scope, string shortCode, CancellationToken ct);

    /// <summary>The programme of the faculty with this code, or null.</summary>
    Task<ProgramInfo?> FindProgramByCodeAsync(IUnitOfWorkScope scope, Guid facultyId, string code, CancellationToken ct);

    /// <summary>The department with this code, or null.</summary>
    Task<DepartmentInfo?> FindDepartmentByCodeAsync(IUnitOfWorkScope scope, string code, CancellationToken ct);
}
