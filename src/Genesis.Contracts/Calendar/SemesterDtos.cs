using System.Text.Json.Serialization;

namespace Genesis.Contracts.Calendar;

/// <summary>A semester (P09 §3.1).</summary>
/// <param name="Id">Identifier.</param>
/// <param name="AcademicYearId">Owning academic year.</param>
/// <param name="Number">Semester number within the year.</param>
/// <param name="StartDate">First day.</param>
/// <param name="EndDate">Last day.</param>
/// <param name="Status">One of <c>setup</c>, <c>planning</c>, <c>teaching</c>, <c>archived</c>.</param>
/// <param name="WeekCount">Number of teaching weeks.</param>
public sealed record SemesterDto(
    Guid Id,
    Guid AcademicYearId,
    int Number,
    DateOnly StartDate,
    DateOnly EndDate,
    string Status,
    int WeekCount);

/// <summary>
/// Body of <c>POST /semesters</c>. There is no copy member: copying exists only as <c>copyFrom</c> on
/// <c>POST /academic-years</c> (D-17). The status is always <c>setup</c> on creation.
/// </summary>
/// <param name="AcademicYearId">Owning academic year.</param>
/// <param name="Number">Semester number within the year.</param>
/// <param name="StartDate">First day.</param>
/// <param name="EndDate">Last day.</param>
/// <param name="Vacations">Date ranges without teaching.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SemesterCreate(
    Guid AcademicYearId,
    int Number,
    DateOnly StartDate,
    DateOnly EndDate,
    IReadOnlyList<DateRangeDto> Vacations);

/// <summary>Body of <c>PATCH /semesters/{id}</c>; a null member is absent and leaves the value unchanged (F-15).</summary>
/// <param name="Status">New status, or null.</param>
/// <param name="StartDate">New first day, or null.</param>
/// <param name="EndDate">New last day, or null.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SemesterPatch(string? Status = null, DateOnly? StartDate = null, DateOnly? EndDate = null);
