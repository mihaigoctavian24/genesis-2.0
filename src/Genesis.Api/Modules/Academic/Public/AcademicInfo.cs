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

/// <summary>A course with the entity tag its updates need.</summary>
/// <param name="Course">The course in its API form.</param>
/// <param name="ETag">The row's entity tag.</param>
public sealed record CourseInfo(CourseDto Course, string ETag);

/// <summary>An offering with the entity tag its updates need.</summary>
/// <param name="Offering">The offering in its API form.</param>
/// <param name="ETag">The row's entity tag.</param>
public sealed record OfferingInfo(OfferingDto Offering, string ETag);
