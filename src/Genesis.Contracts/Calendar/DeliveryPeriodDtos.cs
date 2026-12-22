using System.Text.Json.Serialization;

namespace Genesis.Contracts.Calendar;

/// <summary>A delivery period; the week set travels as an int64 mask and as the list of weeks (D-13).</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Code">Short code, unique within the semester.</param>
/// <param name="Label">Display label.</param>
/// <param name="FirstWeek">Lowest week of the period.</param>
/// <param name="LastWeek">Highest week of the period.</param>
/// <param name="WeekMask">Weeks as a bit set, bit (w - 1) for week w.</param>
/// <param name="Weeks">The same weeks as numbers.</param>
/// <param name="IsDefault">True for a period created from the defaults.</param>
/// <param name="LabelEn">English label of a period defined by the general secretariat, or null (the interface translates the default periods).</param>
public sealed record DeliveryPeriodDto(
    Guid Id,
    string Code,
    string Label,
    int FirstWeek,
    int LastWeek,
    long WeekMask,
    IReadOnlyList<int> Weeks,
    bool IsDefault,
    string? LabelEn);

/// <summary>Body to create or replace a delivery period. Only the week list is accepted, never a mask (D-13).</summary>
/// <param name="Code">Short code.</param>
/// <param name="Label">Display label.</param>
/// <param name="Weeks">Weeks of the period.</param>
/// <param name="LabelEn">English label, optional; at most as long as <paramref name="Label"/> may be.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DeliveryPeriodInput(string Code, string Label, IReadOnlyList<int> Weeks, string? LabelEn = null);
