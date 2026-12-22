using System.Text.Json.Serialization;

namespace Genesis.Contracts.Calendar;

/// <summary>A time grid: the teaching window of each weekday and the allowed start times.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Name">Display name.</param>
/// <param name="TickMinutes">Length of one grid tick in minutes.</param>
/// <param name="DayWindow">Window per ISO weekday key (<c>"1"</c> to <c>"7"</c>).</param>
/// <param name="StartTimes">Allowed start times as <c>HH:mm</c>.</param>
/// <param name="SessionMinutes">Minutes of one teaching session on the grid: a multiple of 5, at most 720 and not longer than the widest day window.</param>
public sealed record TimeGridDto(
    Guid Id,
    string Name,
    int TickMinutes,
    IReadOnlyDictionary<string, DayWindowDto> DayWindow,
    IReadOnlyList<string> StartTimes,
    int SessionMinutes);

/// <summary>The window of one weekday, as <c>HH:mm</c> times.</summary>
/// <param name="Start">Opening time.</param>
/// <param name="End">Closing time.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DayWindowDto(string Start, string End);

/// <summary>Body of <c>POST /time-grids</c>.</summary>
/// <param name="Name">Display name.</param>
/// <param name="TickMinutes">Length of one grid tick in minutes.</param>
/// <param name="DayWindow">Window per ISO weekday key.</param>
/// <param name="StartTimes">Allowed start times as <c>HH:mm</c>.</param>
/// <param name="SessionMinutes">Minutes of one teaching session; 80 when absent.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TimeGridCreate(
    string Name,
    int TickMinutes,
    IReadOnlyDictionary<string, DayWindowDto> DayWindow,
    IReadOnlyList<string> StartTimes,
    int? SessionMinutes = null);

/// <summary>Body of <c>PATCH /time-grids/{id}</c>; a null member is absent (F-15).</summary>
/// <param name="Name">New name, or null.</param>
/// <param name="TickMinutes">New tick length, or null.</param>
/// <param name="DayWindow">New windows, or null.</param>
/// <param name="StartTimes">New start times, or null.</param>
/// <param name="SessionMinutes">New session length, or null.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TimeGridPatch(
    string? Name = null,
    int? TickMinutes = null,
    IReadOnlyDictionary<string, DayWindowDto>? DayWindow = null,
    IReadOnlyList<string>? StartTimes = null,
    int? SessionMinutes = null);
