using Genesis.Contracts.Academic;

namespace Genesis.Api.Modules.Academic.Public;

/// <summary>A faculty with the entity tag its updates need.</summary>
/// <param name="Faculty">The faculty in its API form.</param>
/// <param name="ETag">The row's entity tag.</param>
public sealed record FacultyInfo(FacultyDto Faculty, string ETag);

/// <summary>A department with the entity tag its updates need.</summary>
/// <param name="Department">The department in its API form.</param>
/// <param name="ETag">The row's entity tag.</param>
public sealed record DepartmentInfo(DepartmentDto Department, string ETag);

/// <summary>A programme with the entity tag its updates need.</summary>
/// <param name="Program">The programme in its API form.</param>
/// <param name="ETag">The row's entity tag.</param>
public sealed record ProgramInfo(ProgramDto Program, string ETag);

/// <summary>A student-group node with the entity tag its updates need.</summary>
/// <param name="Group">The node in its API form.</param>
/// <param name="ETag">The row's entity tag.</param>
public sealed record GroupInfo(GroupDto Group, string ETag);

/// <summary>The programmes of a faculty and their group trees in one academic year.</summary>
/// <param name="Programs">Programmes of the faculty.</param>
/// <param name="ProgramsWithGroups">Programmes that have at least one group node in the academic year.</param>
/// <param name="Groups">Group nodes of those programmes in the academic year.</param>
public sealed record ProgramStructureCounts(int Programs, int ProgramsWithGroups, int Groups);

/// <summary>A course with the entity tag its updates need.</summary>
/// <param name="Course">The course in its API form.</param>
/// <param name="ETag">The row's entity tag.</param>
public sealed record CourseInfo(CourseDto Course, string ETag);

/// <summary>The place of a component in the academic structure, for the modules that attach rules to it.</summary>
/// <param name="Id">The component.</param>
/// <param name="OfferingId">The offering the component belongs to.</param>
/// <param name="SemesterId">The semester of the offering.</param>
/// <param name="InitiatingFacultyId">The faculty that owns the offering.</param>
/// <param name="ProgramId">The programme whose curriculum holds the course.</param>
/// <param name="RecurrencePolicy">One of <c>derived</c>, <c>weekly</c>, <c>biweekly</c>, <c>custom</c>.</param>
public sealed record ComponentRef(Guid Id, Guid OfferingId, Guid SemesterId, Guid InitiatingFacultyId, Guid ProgramId, string RecurrencePolicy);

/// <summary>The place of a section in the academic structure, for the modules that attach rules to it.</summary>
/// <param name="Id">The section.</param>
/// <param name="ComponentId">The component of the section.</param>
/// <param name="OfferingId">The offering the component belongs to.</param>
/// <param name="SemesterId">The semester of the offering.</param>
/// <param name="InitiatingFacultyId">The faculty that owns the offering.</param>
/// <param name="SchedulingFacultyId">The faculty that schedules the section.</param>
/// <param name="ProgramId">The programme whose curriculum holds the course.</param>
/// <param name="RecurrencePolicy">The recurrence policy of the component.</param>
public sealed record SectionRef(
    Guid Id,
    Guid ComponentId,
    Guid OfferingId,
    Guid SemesterId,
    Guid InitiatingFacultyId,
    Guid SchedulingFacultyId,
    Guid ProgramId,
    string RecurrencePolicy);

/// <summary>An offering with the entity tag its updates need.</summary>
/// <param name="Offering">The offering in its API form.</param>
/// <param name="ETag">The row's entity tag.</param>
public sealed record OfferingInfo(OfferingDto Offering, string ETag);
