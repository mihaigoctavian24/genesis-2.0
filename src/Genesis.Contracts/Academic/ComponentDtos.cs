using System.Text.Json;

namespace Genesis.Contracts.Academic;

/// <summary>One meeting series of a section: a recurring session pattern the timetable engine places as one unit.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Ordinal">Position of the series in its section, from 1; it identifies the series across regenerations.</param>
/// <param name="Pattern">One of <c>weekly</c>, <c>biweekly</c>, <c>custom</c>.</param>
/// <param name="Parity">For a biweekly series <c>odd</c> or <c>even</c> when fixed, else <c>free</c>.</param>
/// <param name="WeekMask">The weeks of a custom series as a bit set (bit w-1 is week w); null for a weekly or biweekly series, which follow the delivery period.</param>
/// <param name="Weeks">The same weeks as numbers; empty when there is no mask.</param>
/// <param name="DurationMinutes">Length of one session.</param>
public sealed record SeriesDto(
    Guid Id,
    int Ordinal,
    string Pattern,
    string Parity,
    long? WeekMask,
    IReadOnlyList<int> Weeks,
    int DurationMinutes);

/// <summary>A section of a component: the group of students that attends the sessions together, and its series.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Label">Label, unique within the component; the code of the group the section is made of.</param>
/// <param name="ExpectedSize">Expected number of students.</param>
/// <param name="SchedulingFacultyId">The faculty that schedules the section.</param>
/// <param name="GroupIds">The student groups the section is made of.</param>
/// <param name="Series">The meeting series of the section, by ordinal.</param>
public sealed record SectionDto(
    Guid Id,
    string Label,
    int ExpectedSize,
    Guid SchedulingFacultyId,
    IReadOnlyList<Guid> GroupIds,
    IReadOnlyList<SeriesDto> Series);

/// <summary>One activity of an offering (lecture, seminar, laboratory or project) with its sections and series.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="OfferingId">The offering.</param>
/// <param name="ActivityType">One of <c>lecture</c>, <c>seminar</c>, <c>lab</c>, <c>project</c>.</param>
/// <param name="TotalSessions">Sessions each section attends over the delivery period, 1 to 126.</param>
/// <param name="SessionMinutes">Length of one session.</param>
/// <param name="AudienceLevel">The level of the student-group tree the sections are made of: <c>year</c>, <c>series</c>, <c>group</c> or <c>subgroup</c>.</param>
/// <param name="RoomTypes">The room types the sessions may use.</param>
/// <param name="RequiredFeatures">The room features the sessions need, a JSON object keyed by the room-feature catalog.</param>
/// <param name="RecurrencePolicy">One of <c>derived</c>, <c>weekly</c>, <c>biweekly</c>, <c>custom</c>.</param>
/// <param name="CustomWeekMask">The weeks of a custom policy as a bit set; null for the other policies.</param>
/// <param name="Parity">The parity fixed for biweekly series: <c>odd</c>, <c>even</c> or <c>free</c>.</param>
/// <param name="NeedsPattern">True when the pattern was derived and ambiguous, so a secretariat should confirm or choose the weeks.</param>
/// <param name="Sections">The sections of the component.</param>
public sealed record ComponentDto(
    Guid Id,
    Guid OfferingId,
    string ActivityType,
    int TotalSessions,
    int SessionMinutes,
    string AudienceLevel,
    IReadOnlyList<string> RoomTypes,
    JsonElement RequiredFeatures,
    string RecurrencePolicy,
    long? CustomWeekMask,
    string Parity,
    bool NeedsPattern,
    IReadOnlyList<SectionDto> Sections);
