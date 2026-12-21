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

/// <summary>The change of a component by its initiating faculty's secretariat; a field left out keeps its value.</summary>
/// <param name="TotalSessions">Sessions each section attends over the delivery period, 1 to 126.</param>
/// <param name="SessionMinutes">Length of one session, a multiple of 5 minutes that fits the widest day window of the program's time grid.</param>
/// <param name="AudienceLevel">One of <c>year</c>, <c>series</c>, <c>group</c>, <c>subgroup</c>.</param>
/// <param name="RoomTypes">A non-empty set of room types.</param>
/// <param name="RequiredFeatures">The room features the sessions need, a JSON object keyed by the room-feature catalog.</param>
/// <param name="RecurrencePolicy">One of <c>derived</c>, <c>weekly</c>, <c>biweekly</c>, <c>custom</c>; the series are derived again from it.</param>
/// <param name="CustomWeekMask">The weeks of the <c>custom</c> policy as a bit set inside the delivery period; required with that policy and ignored otherwise.</param>
/// <param name="Parity">Fixed parity of the biweekly series: <c>odd</c>, <c>even</c> or <c>free</c>; only for the <c>derived</c> and <c>biweekly</c> policies.</param>
public sealed record ComponentUpdate(
    int? TotalSessions = null,
    int? SessionMinutes = null,
    string? AudienceLevel = null,
    IReadOnlyList<string>? RoomTypes = null,
    JsonElement? RequiredFeatures = null,
    string? RecurrencePolicy = null,
    long? CustomWeekMask = null,
    string? Parity = null);

/// <summary>A series of a section the regeneration touched.</summary>
/// <param name="SectionId">The section.</param>
/// <param name="Ordinal">The series' ordinal in the section.</param>
public sealed record SeriesRefDto(Guid SectionId, int Ordinal);

/// <summary>What a regeneration did to the meeting series of a component, matched by ordinal.</summary>
/// <param name="Kept">Series that already had the derived values.</param>
/// <param name="Updated">Series whose values changed in place; their identity and placements stay.</param>
/// <param name="Added">Series that are new.</param>
/// <param name="Removed">Series that the derivation no longer has and that nothing referred to.</param>
public sealed record SeriesDiffDto(
    IReadOnlyList<SeriesRefDto> Kept,
    IReadOnlyList<SeriesRefDto> Updated,
    IReadOnlyList<SeriesRefDto> Added,
    IReadOnlyList<SeriesRefDto> Removed);

/// <summary>Something a secretariat should look at in an accepted component change.</summary>
/// <param name="Code">Stable code, for example <c>academic.component.mask_session_mismatch</c>.</param>
/// <param name="MaskWeeks">For a mask warning, the number of weeks of the mask.</param>
/// <param name="Sessions">For a mask warning, the number of sessions of the component.</param>
public sealed record ComponentWarningDto(string Code, int? MaskWeeks, int? Sessions);

/// <summary>The component after an update, what the regeneration did to its series, and the warnings of the change.</summary>
/// <param name="Component">The component with its sections and series.</param>
/// <param name="SeriesDiff">The series that were kept, updated, added or removed.</param>
/// <param name="Warnings">What the change accepted but a secretariat should check; empty when there is none.</param>
public sealed record ComponentUpdateResultDto(ComponentDto Component, SeriesDiffDto SeriesDiff, IReadOnlyList<ComponentWarningDto> Warnings);
