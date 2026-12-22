using System.Globalization;
using Genesis.Api.Modules.Calendar.Public;
using Genesis.Contracts.Bookings;
using Genesis.Scheduling.Model;

namespace Genesis.Api.Modules.Bookings.Application;

/// <summary>One interval a booking takes on its room.</summary>
/// <param name="Week">The teaching week of the interval; null for a day outside every teaching week.</param>
/// <param name="Start">Start instant.</param>
/// <param name="End">End instant, exclusive.</param>
internal sealed record BookingSlot(int? Week, DateTimeOffset Start, DateTimeOffset End);

/// <summary>What a request for a booking expands to.</summary>
/// <param name="Slots">One slot per teaching week of the mask, or the one slot of a single booking.</param>
/// <param name="Mask">The weeks of a weekly booking; empty for a single booking.</param>
internal sealed record BookingExpansionResult(IReadOnlyList<BookingSlot> Slots, WeekMask Mask);

/// <summary>
/// The shape checks of a request for a booking and its expansion into intervals. Recurrence is only the mask of weeks
/// (ADR-0003): a weekly booking becomes one slot for each week of the mask, on the date the semester's calendar gives that week.
/// </summary>
internal static class BookingExpansion
{
    internal const int MaxTitleLength = 200;

    internal static readonly string[] Kinds = ["event", "exam", "maintenance", "hold"];

    /// <summary>The problems of the request that need no database; empty when it is well formed.</summary>
    public static Dictionary<string, string[]> Validate(BookingCreate body, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(body);
        var errors = new Dictionary<string, string[]>();
        if (body.SemesterId == Guid.Empty)
        {
            errors["semesterId"] = ["The semester is required."];
        }

        if (body.RoomId == Guid.Empty)
        {
            errors["roomId"] = ["The room is required."];
        }

        if (!Kinds.Contains(body.Kind, StringComparer.Ordinal))
        {
            errors["kind"] = ["Use event, exam, maintenance or hold."];
        }

        if (body.PatternKind is not ("single" or "weekly"))
        {
            errors["patternKind"] = ["Use single or weekly."];
        }

        if (string.IsNullOrWhiteSpace(body.Title) || body.Title.Length > MaxTitleLength)
        {
            errors["title"] = [string.Create(CultureInfo.InvariantCulture, $"Give a title of 1 to {MaxTitleLength} characters.")];
        }

        if (body.End <= body.Start)
        {
            errors["end"] = ["The end is after the start."];
        }

        if (body.Hold)
        {
            if (body.ExpiresAt is not { } expiry)
            {
                errors["expiresAt"] = ["A hold needs the instant it lapses."];
            }
            else if (expiry <= now)
            {
                errors["expiresAt"] = ["The hold must lapse in the future."];
            }
        }
        else
        {
            if (body.ExpiresAt is not null)
            {
                errors["expiresAt"] = ["Only a hold lapses; send hold true or leave this out."];
            }

            if (body.Kind == "hold")
            {
                errors["hold"] = ["A booking of kind hold is provisional; send hold true."];
            }
        }

        if (body.PatternKind == "single")
        {
            if (body.Date is null)
            {
                errors["date"] = ["A single booking needs its day."];
            }

            if (body.Weekday is not null || body.Weeks is { Count: > 0 } || body.WeekMaskHex is not null)
            {
                errors["patternKind"] = ["A single booking has no weekday, weeks or week mask."];
            }
        }
        else if (body.PatternKind == "weekly")
        {
            if (body.Weekday is not (>= 1 and <= 7))
            {
                errors["weekday"] = ["Use an ISO weekday, 1 = Monday to 7 = Sunday."];
            }

            if (body.Date is not null)
            {
                errors["date"] = ["A weekly booking has no day; give the weekday and the weeks."];
            }

            if (body.Weeks is { Count: > 0 } && body.WeekMaskHex is not null)
            {
                errors["weeks"] = ["Give the weeks or the week mask, not both."];
            }
            else if (!TryReadMask(body, out _, out var maskError))
            {
                errors[body.WeekMaskHex is null ? "weeks" : "weekMaskHex"] = [maskError];
            }
        }

        return errors;
    }

    /// <summary>
    /// The slots of the request in the semester's calendar, or null with the reason when the booking does not fit: no week at all
    /// or a week the semester does not have is <see cref="BookingExpansionProblem.OutsideSemester"/>, a wall-clock time that does
    /// not exist (the hour skipped when the clocks go forward) is <see cref="BookingExpansionProblem.NonexistentTime"/>.
    /// </summary>
    public static BookingExpansionResult? Expand(BookingCreate body, SemesterCalendarView calendar, TimeZoneInfo zone, out BookingExpansionProblem problem)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(calendar);
        ArgumentNullException.ThrowIfNull(zone);
        problem = BookingExpansionProblem.None;

        if (body.PatternKind == "single")
        {
            var day = body.Date!.Value;
            if (!TryInstants(day, body.Start, body.End, zone, out var start, out var end))
            {
                problem = BookingExpansionProblem.NonexistentTime;
                return null;
            }

            return new BookingExpansionResult([new BookingSlot(calendar.WeekOf(day), start, end)], WeekMask.Empty);
        }

        TryReadMask(body, out var mask, out _);
        if (mask.IsEmpty || mask.Weeks().Any(week => calendar.Weeks.All(w => w.WeekNo != week)))
        {
            problem = BookingExpansionProblem.OutsideSemester;
            return null;
        }

        var slots = new List<BookingSlot>(mask.Count);
        foreach (var week in mask.Weeks())
        {
            var monday = calendar.Weeks.First(w => w.WeekNo == week).Monday;
            var day = monday.AddDays(body.Weekday!.Value - 1);
            if (!TryInstants(day, body.Start, body.End, zone, out var start, out var end))
            {
                problem = BookingExpansionProblem.NonexistentTime;
                return null;
            }

            slots.Add(new BookingSlot(week, start, end));
        }

        return new BookingExpansionResult(slots, mask);
    }

    /// <summary>Reads the weeks of a weekly request, from the list or from the hexadecimal mask.</summary>
    public static bool TryReadMask(BookingCreate body, out WeekMask mask, out string error)
    {
        ArgumentNullException.ThrowIfNull(body);
        mask = WeekMask.Empty;
        error = string.Empty;

        if (body.WeekMaskHex is { } hex)
        {
            return TryParseHex(hex, out mask, out error);
        }

        if (body.Weeks is not { } weeks)
        {
            error = "Give the weeks of the booking, or a week mask.";
            return false;
        }

        if (weeks.Count > WeekMask.MaxWeeks || weeks.Any(w => w is < 1 or > WeekMask.MaxWeeks))
        {
            error = string.Create(CultureInfo.InvariantCulture, $"Use week numbers from 1 to {WeekMask.MaxWeeks}.");
            return false;
        }

        mask = WeekMask.FromWeeks(weeks);
        return true;
    }

    /// <summary>The hexadecimal text of a stored mask, or null for a single booking.</summary>
    public static string? ToHex(long? stored) => stored is { } bits ? WeekMask.FromInt64(bits).ToHex() : null;

    /// <summary>The weeks of a stored mask.</summary>
    public static IReadOnlyList<int> ToWeeks(long? stored) => stored is { } bits ? [.. WeekMask.FromInt64(bits).Weeks()] : [];

    private static bool TryParseHex(string text, out WeekMask mask, out string error)
    {
        mask = WeekMask.Empty;
        var digits = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..] : text;
        if (digits.Length is 0 or > 16
            || !ulong.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var bits)
            || bits > WeekMask.AllWeeks)
        {
            error = "Use a hexadecimal week mask of at most 63 weeks, like 0x7F.";
            return false;
        }

        mask = new WeekMask(bits);
        error = string.Empty;
        return true;
    }

    private static bool TryInstants(DateOnly day, TimeOnly startTime, TimeOnly endTime, TimeZoneInfo zone, out DateTimeOffset start, out DateTimeOffset end)
    {
        start = end = default;
        var localStart = day.ToDateTime(startTime, DateTimeKind.Unspecified);
        var localEnd = day.ToDateTime(endTime, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(localStart) || zone.IsInvalidTime(localEnd))
        {
            return false;
        }

        start = new DateTimeOffset(localStart, zone.GetUtcOffset(localStart));
        end = new DateTimeOffset(localEnd, zone.GetUtcOffset(localEnd));
        return end > start;
    }
}

/// <summary>Why a booking could not be expanded into intervals.</summary>
internal enum BookingExpansionProblem
{
    /// <summary>No problem.</summary>
    None,

    /// <summary>The mask is empty or names a week the semester does not have.</summary>
    OutsideSemester,

    /// <summary>The wall-clock time does not exist on that day.</summary>
    NonexistentTime,
}
