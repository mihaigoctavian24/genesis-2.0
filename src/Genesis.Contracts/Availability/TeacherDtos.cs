using System.Text.Json;
using System.Text.Json.Serialization;

namespace Genesis.Contracts.Availability;

/// <summary>One faculty a teacher is affiliated with, and how.</summary>
/// <param name="FacultyId">The faculty.</param>
/// <param name="Role"><c>tenured</c> or <c>associate</c>.</param>
public sealed record TeacherAffiliationDto(Guid FacultyId, string Role);

/// <summary>A teacher of the university. A teacher is one record for the whole university, whichever faculties they teach in.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Email">The address, or null when the caller is not the general secretariat, a secretariat the teacher is affiliated with, or the teacher.</param>
/// <param name="FullName">Full name.</param>
/// <param name="AcademicTitle">Academic title, when known.</param>
/// <param name="PrimaryFacultyId">The faculty the teacher mainly belongs to.</param>
/// <param name="DepartmentId">The department, when known.</param>
/// <param name="Employment"><c>tenured</c>, <c>associate</c> or <c>external</c>.</param>
/// <param name="Preferences">The teacher's own preferences, a JSON object.</param>
/// <param name="IsActive">False once the teacher is deactivated.</param>
/// <param name="HasAccount">Whether the teacher has signed in and is linked to an account.</param>
/// <param name="Affiliations">Every faculty the teacher is affiliated with, the primary one included.</param>
public sealed record TeacherDto(
    Guid Id,
    string? Email,
    string FullName,
    string? AcademicTitle,
    Guid PrimaryFacultyId,
    Guid? DepartmentId,
    string Employment,
    JsonElement Preferences,
    bool IsActive,
    bool HasAccount,
    IReadOnlyList<TeacherAffiliationDto> Affiliations);

/// <summary>
/// Body of <c>POST /teachers</c>. A teacher is unique by e-mail address: an address that already exists answers with the
/// existing teacher, and a faculty secretariat's own faculty is added to its affiliations.
/// </summary>
/// <param name="Email">The address; compared without regard to case.</param>
/// <param name="FullName">Full name.</param>
/// <param name="Employment"><c>tenured</c>, <c>associate</c> or <c>external</c>.</param>
/// <param name="AcademicTitle">Academic title.</param>
/// <param name="DepartmentId">The department, which must exist.</param>
/// <param name="FacultyId">The primary faculty of a new teacher: required of the general secretariat, and of a faculty secretariat that manages several faculties.</param>
/// <param name="AffiliationRole"><c>tenured</c> or <c>associate</c>, the way the faculty is affiliated; defaults to <c>tenured</c> for a tenured teacher and <c>associate</c> otherwise.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TeacherCreate(
    string Email,
    string FullName,
    string Employment,
    string? AcademicTitle = null,
    Guid? DepartmentId = null,
    Guid? FacultyId = null,
    string? AffiliationRole = null);

/// <summary>
/// Body of <c>PATCH /teachers/{id}</c>; a null member is absent (F-15). The address never changes. A teacher changes only their
/// own academic title and preferences; only the general secretariat changes the primary faculty.
/// </summary>
/// <param name="FullName">New name, or null.</param>
/// <param name="AcademicTitle">New title, or null; an empty string clears it.</param>
/// <param name="DepartmentId">New department, or null.</param>
/// <param name="Employment">New employment, or null.</param>
/// <param name="Preferences">New preferences (a JSON object), or null.</param>
/// <param name="IsActive">False deactivates the teacher, true reactivates them.</param>
/// <param name="PrimaryFacultyId">
/// New primary faculty, or null; the teacher stays affiliated with it and with the faculty that was primary before.
/// </param>
/// <param name="ClearDepartment">True removes the department; it cannot be combined with <paramref name="DepartmentId"/>.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TeacherPatch(
    string? FullName = null,
    string? AcademicTitle = null,
    Guid? DepartmentId = null,
    string? Employment = null,
    JsonElement? Preferences = null,
    bool? IsActive = null,
    Guid? PrimaryFacultyId = null,
    bool? ClearDepartment = null);
