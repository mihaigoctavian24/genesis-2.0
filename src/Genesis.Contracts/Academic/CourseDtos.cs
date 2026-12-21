using System.Text.Json.Serialization;

namespace Genesis.Contracts.Academic;

/// <summary>A course of a programme's curriculum.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="OwnerProgramId">The programme whose curriculum holds the course.</param>
/// <param name="Code">Code, unique within the programme.</param>
/// <param name="Name">Display name.</param>
/// <param name="NameEn">English name, when there is one.</param>
/// <param name="StudyYear">Year of study, 1 to 6.</param>
/// <param name="SemesterNo">Semester of the year of study: 1 or 2.</param>
/// <param name="Ects">Credits, 0 to 30.</param>
/// <param name="NominalWeeklyHours">Hours per week by activity type (<c>lecture</c>, <c>seminar</c>, <c>lab</c>, <c>project</c>), whole numbers.</param>
/// <param name="IsOptional">True for an optional course.</param>
/// <param name="DepartmentId">The department that teaches the course, when known.</param>
public sealed record CourseDto(
    Guid Id,
    Guid OwnerProgramId,
    string Code,
    string Name,
    string? NameEn,
    int StudyYear,
    int SemesterNo,
    int Ects,
    IReadOnlyDictionary<string, int> NominalWeeklyHours,
    bool IsOptional,
    Guid? DepartmentId);

/// <summary>Body of <c>POST /courses</c>.</summary>
/// <param name="OwnerProgramId">The programme whose curriculum holds the course.</param>
/// <param name="Code">Code, unique within the programme.</param>
/// <param name="Name">Display name.</param>
/// <param name="StudyYear">Year of study, 1 to 6.</param>
/// <param name="SemesterNo">Semester of the year of study: 1 or 2.</param>
/// <param name="Ects">Credits, 0 to 30.</param>
/// <param name="NominalWeeklyHours">Hours per week by activity type; the keys are <c>lecture</c>, <c>seminar</c>, <c>lab</c> and <c>project</c>, the values whole numbers from 0 to 40.</param>
/// <param name="NameEn">English name.</param>
/// <param name="IsOptional">True for an optional course.</param>
/// <param name="DepartmentId">The department that teaches the course.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CourseCreate(
    Guid OwnerProgramId,
    string Code,
    string Name,
    int StudyYear,
    int SemesterNo,
    int Ects,
    IReadOnlyDictionary<string, decimal> NominalWeeklyHours,
    string? NameEn = null,
    bool IsOptional = false,
    Guid? DepartmentId = null);

/// <summary>Body of <c>PATCH /courses/{id}</c>; a null member is absent (F-15). The programme and the code never change.</summary>
/// <param name="Name">New name, or null.</param>
/// <param name="NameEn">New English name, or null; an empty string clears it.</param>
/// <param name="StudyYear">New year of study, or null.</param>
/// <param name="SemesterNo">New semester, or null.</param>
/// <param name="Ects">New credits, or null.</param>
/// <param name="NominalWeeklyHours">New hours per week, replacing the old ones, or null.</param>
/// <param name="IsOptional">New optional flag, or null.</param>
/// <param name="DepartmentId">New department, or null.</param>
/// <param name="ClearDepartment">True removes the department.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CoursePatch(
    string? Name = null,
    string? NameEn = null,
    int? StudyYear = null,
    int? SemesterNo = null,
    int? Ects = null,
    IReadOnlyDictionary<string, decimal>? NominalWeeklyHours = null,
    bool? IsOptional = null,
    Guid? DepartmentId = null,
    bool? ClearDepartment = null);
