using System.Text.Json.Serialization;

namespace Genesis.Contracts.Calendar;

/// <summary>A teaching week of a semester.</summary>
/// <param name="WeekNo">Week number, from 1.</param>
/// <param name="Monday">Monday of the week.</param>
/// <param name="Parity">Either <c>odd</c> or <c>even</c>.</param>
public sealed record TeachingWeekDto(int WeekNo, DateOnly Monday, string Parity);

/// <summary>One item of the body of <c>PUT /semesters/{id}/weeks</c>: the Monday of the week at its position (week 1 first).</summary>
/// <param name="Monday">New Monday of the week.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TeachingWeekUpdate(DateOnly Monday);
