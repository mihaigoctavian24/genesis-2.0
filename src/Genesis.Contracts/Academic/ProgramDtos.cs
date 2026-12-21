using System.Text.Json.Serialization;

namespace Genesis.Contracts.Academic;

/// <summary>A study programme of a faculty.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="FacultyId">The faculty that runs the programme.</param>
/// <param name="Code">Code, unique within the faculty.</param>
/// <param name="Name">Display name.</param>
/// <param name="Cycle"><c>bachelor</c>, <c>master</c> or <c>doctorate</c>.</param>
/// <param name="Language">Language of instruction: <c>ro</c>, <c>en</c>, <c>fr</c> or <c>de</c>.</param>
/// <param name="StudyForm"><c>full_time</c>, <c>part_time</c> or <c>distance</c>.</param>
/// <param name="CalendarMode"><c>standard</c> or <c>modular</c>.</param>
/// <param name="TimeGridId">The time grid the programme's timetable uses.</param>
/// <param name="DurationYears">Length of the programme, 1 to 6 years.</param>
/// <param name="IsActive">False once the programme is deactivated.</param>
public sealed record ProgramDto(
    Guid Id,
    Guid FacultyId,
    string Code,
    string Name,
    string Cycle,
    string Language,
    string StudyForm,
    string CalendarMode,
    Guid TimeGridId,
    int DurationYears,
    bool IsActive);

/// <summary>Body of <c>POST /programs</c>.</summary>
/// <param name="FacultyId">The faculty that runs the programme.</param>
/// <param name="Code">Code, unique within the faculty.</param>
/// <param name="Name">Display name.</param>
/// <param name="Cycle"><c>bachelor</c>, <c>master</c> or <c>doctorate</c>.</param>
/// <param name="Language">Language of instruction: <c>ro</c>, <c>en</c>, <c>fr</c> or <c>de</c>.</param>
/// <param name="StudyForm"><c>full_time</c>, <c>part_time</c> or <c>distance</c>.</param>
/// <param name="CalendarMode"><c>standard</c> or <c>modular</c>.</param>
/// <param name="TimeGridId">The time grid; it must exist.</param>
/// <param name="DurationYears">Length of the programme, 1 to 6 years.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProgramCreate(
    Guid FacultyId,
    string Code,
    string Name,
    string Cycle,
    string Language,
    string StudyForm,
    string CalendarMode,
    Guid TimeGridId,
    int DurationYears);

/// <summary>Body of <c>PATCH /programs/{id}</c>; a null member is absent (F-15). The faculty, the code and the cycle never change.</summary>
/// <param name="Name">New name, or null.</param>
/// <param name="Language">New language, or null.</param>
/// <param name="StudyForm">New study form, or null.</param>
/// <param name="CalendarMode">New calendar mode, or null.</param>
/// <param name="TimeGridId">New time grid, or null.</param>
/// <param name="DurationYears">New length, or null.</param>
/// <param name="IsActive">False deactivates the programme, true reactivates it.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProgramPatch(
    string? Name = null,
    string? Language = null,
    string? StudyForm = null,
    string? CalendarMode = null,
    Guid? TimeGridId = null,
    int? DurationYears = null,
    bool? IsActive = null);
