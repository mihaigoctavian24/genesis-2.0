using System.Text.Json.Serialization;

namespace Genesis.Contracts.Availability;

/// <summary>One recurrent interval of a teacher's availability.</summary>
/// <param name="Day">ISO weekday, 1 (Monday) to 7 (Sunday).</param>
/// <param name="Start">Start time as <c>HH:mm</c>, on a five-minute mark.</param>
/// <param name="End">End time as <c>HH:mm</c>, on a five-minute mark and after the start.</param>
/// <param name="Kind"><c>unavailable</c>, <c>avoid</c> or <c>preferred</c>.</param>
/// <param name="WeekMask">The weeks of the semester the interval holds in, as a bit set (bit w-1 is week w); null for every week.</param>
public sealed record AvailabilityIntervalDto(int Day, string Start, string End, string Kind, long? WeekMask = null);

/// <summary>An occurrence of a published timetable that new <c>unavailable</c> intervals cover.</summary>
/// <param name="OccurrenceId">The occurrence.</param>
/// <param name="Day">ISO weekday.</param>
/// <param name="StartsAt">When it starts.</param>
/// <param name="Course">The course name.</param>
/// <param name="FacultyId">The faculty of the timetable.</param>
public sealed record AffectedOccurrenceDto(Guid OccurrenceId, int Day, DateTimeOffset StartsAt, string Course, Guid FacultyId);

/// <summary>
/// The one recurrent availability of a teacher in a semester; it holds at every faculty the teacher is affiliated with.
/// </summary>
/// <param name="TeacherId">The teacher.</param>
/// <param name="SemesterId">The semester.</param>
/// <param name="Intervals">The intervals by day and start.</param>
/// <param name="EditedOnBehalf">True when the answer to a change was made by someone other than the teacher (a faculty secretariat); false on a read.</param>
/// <param name="AffectedPublishedOccurrences">
/// The published occurrences the new <c>unavailable</c> intervals cover. Always empty until timetables can be published, so
/// an empty list does not yet mean that nothing is covered.
/// </param>
public sealed record AvailabilityDto(
    Guid TeacherId,
    Guid SemesterId,
    IReadOnlyList<AvailabilityIntervalDto> Intervals,
    bool EditedOnBehalf,
    IReadOnlyList<AffectedOccurrenceDto> AffectedPublishedOccurrences);

/// <summary>Body of <c>PUT /teachers/{id}/availability</c>: the intervals replace the semester's availability.</summary>
/// <param name="Intervals">The intervals; at most 200.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AvailabilityUpdate(IReadOnlyList<AvailabilityIntervalDto> Intervals);
