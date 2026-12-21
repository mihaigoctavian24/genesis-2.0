using System.Text.Json.Serialization;

namespace Genesis.Contracts.Calendar;

/// <summary>A planning phase of a semester with its date window.</summary>
/// <param name="PhaseNo">Phase number.</param>
/// <param name="Name">Display name of the phase.</param>
/// <param name="StartsOn">First day of the phase.</param>
/// <param name="EndsOn">Last day of the phase.</param>
public sealed record PlanningPhaseDto(int PhaseNo, string Name, DateOnly StartsOn, DateOnly EndsOn);

/// <summary>One phase window in a request to set the phases of a semester.</summary>
/// <param name="PhaseNo">Phase number.</param>
/// <param name="StartsOn">First day of the phase.</param>
/// <param name="EndsOn">Last day of the phase.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PlanningPhaseInput(int PhaseNo, DateOnly StartsOn, DateOnly EndsOn);
