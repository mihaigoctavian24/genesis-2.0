using System.Text.Json.Serialization;

namespace Genesis.Contracts.Calendar;

/// <summary>An academic year (P09 §3.1).</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Label">Canonical label, <c>YYYY-YYYY</c> with an ASCII hyphen.</param>
/// <param name="StartDate">First day of the year.</param>
/// <param name="EndDate">Last day of the year.</param>
public sealed record AcademicYearDto(Guid Id, string Label, DateOnly StartDate, DateOnly EndDate);

/// <summary>Body of <c>POST /academic-years</c>. Copying a structure exists only here, as <see cref="CopyFrom"/> (D-17).</summary>
/// <param name="Label">Year label, <c>YYYY-YYYY</c>.</param>
/// <param name="StartDate">First day of the year.</param>
/// <param name="EndDate">Last day of the year.</param>
/// <param name="CopyFrom">Year whose semester structure is copied, or null.</param>
/// <param name="Semesters">Semesters to create with the year, or null.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AcademicYearCreate(
    string Label,
    DateOnly StartDate,
    DateOnly EndDate,
    Guid? CopyFrom = null,
    IReadOnlyList<SemesterCreateItem>? Semesters = null);

/// <summary>A semester created together with its academic year.</summary>
/// <param name="Number">Semester number within the year (1 or 2).</param>
/// <param name="StartDate">First day of the semester.</param>
/// <param name="EndDate">Last day of the semester.</param>
/// <param name="Vacations">Date ranges without teaching.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SemesterCreateItem(
    int Number,
    DateOnly StartDate,
    DateOnly EndDate,
    IReadOnlyList<DateRangeDto> Vacations);

/// <summary>An inclusive range of dates.</summary>
/// <param name="First">First day.</param>
/// <param name="Last">Last day.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DateRangeDto(DateOnly First, DateOnly Last);
