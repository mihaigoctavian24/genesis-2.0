using System.Globalization;
using System.Text.Json;
using Genesis.Contracts.Availability;
using Genesis.Scheduling.Model;

namespace Genesis.Api.Modules.Availability.Domain;

/// <summary>The kinds of an availability interval.</summary>
internal static class AvailabilityKinds
{
    public const string Unavailable = "unavailable";
    public const string Avoid = "avoid";
    public const string Preferred = "preferred";

    public static readonly IReadOnlyList<string> All = [Unavailable, Avoid, Preferred];
}

/// <summary>The hours of each weekday the institution's timetables may use: the earliest start and the latest end of the day.</summary>
/// <param name="Days">The window by ISO weekday; a day with no entry has no teaching.</param>
internal sealed record InstitutionalWindow(IReadOnlyDictionary<int, (TimeOnly Start, TimeOnly End)> Days)
{
    private static readonly JsonDocumentOptions ParseOptions = new() { MaxDepth = 8 };

    /// <summary>
    /// The window that holds every window of <paramref name="dayWindowJsons"/>: for each weekday the earliest start and the
    /// latest end. A window that is not in the stored shape (<c>{"1": ["08:30", "19:20"], ...}</c>) is ignored.
    /// </summary>
    public static InstitutionalWindow Union(IEnumerable<string> dayWindowJsons)
    {
        ArgumentNullException.ThrowIfNull(dayWindowJsons);
        var days = new Dictionary<int, (TimeOnly Start, TimeOnly End)>();
        foreach (var json in dayWindowJsons)
        {
            foreach (var (day, window) in Parse(json))
            {
                days[day] = days.TryGetValue(day, out var known)
                    ? (known.Start < window.Start ? known.Start : window.Start, known.End > window.End ? known.End : window.End)
                    : window;
            }
        }

        return new InstitutionalWindow(days);
    }

    private static IEnumerable<KeyValuePair<int, (TimeOnly Start, TimeOnly End)>> Parse(string json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, ParseOptions);
        }
        catch (JsonException)
        {
            yield break;
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                yield break;
            }

            foreach (var entry in document.RootElement.EnumerateObject())
            {
                if (int.TryParse(entry.Name, NumberStyles.None, CultureInfo.InvariantCulture, out var day)
                    && day is >= 1 and <= 7
                    && entry.Value is { ValueKind: JsonValueKind.Array } pair
                    && pair.GetArrayLength() == 2
                    && AvailabilityRules.TryParseTime(pair[0].GetString(), out var start)
                    && AvailabilityRules.TryParseTime(pair[1].GetString(), out var end)
                    && end > start)
                {
                    yield return new(day, (start, end));
                }
            }
        }
    }
}

/// <summary>The outcome of checking the intervals of an availability.</summary>
/// <param name="Intervals">The intervals in their domain form, by day and start; empty when there are errors.</param>
/// <param name="Errors">The messages by field path, such as <c>intervals[2].start</c>; empty when the intervals are valid.</param>
internal sealed record AvailabilityCheck(IReadOnlyList<AvailabilityInterval> Intervals, IReadOnlyDictionary<string, string[]> Errors)
{
    public bool IsValid => Errors.Count == 0;
}

/// <summary>
/// The rules of a teacher's recurrent availability (D-28): every interval lies inside the institutional window, starts and ends
/// on a five-minute mark, belongs to the weeks of the semester, and no two intervals of the same kind overlap in time and weeks.
/// Intervals of different kinds may overlap.
/// </summary>
internal static class AvailabilityRules
{
    /// <summary>Most intervals one availability holds.</summary>
    public const int MaxIntervals = 200;

    /// <summary>The grid the times lie on, in minutes.</summary>
    public const int GridMinutes = 5;

    /// <summary>Checks <paramref name="input"/> against the window and the weeks of the semester.</summary>
    /// <param name="input">The intervals as the API received them.</param>
    /// <param name="window">The institutional window.</param>
    /// <param name="semesterWeeks">The teaching weeks of the semester.</param>
    public static AvailabilityCheck Check(IReadOnlyList<AvailabilityIntervalDto>? input, InstitutionalWindow window, WeekMask semesterWeeks)
    {
        ArgumentNullException.ThrowIfNull(window);

        var errors = new Dictionary<string, string[]>();
        if (input is null)
        {
            errors["intervals"] = ["A list of intervals is required; it may be empty."];
            return new AvailabilityCheck([], errors);
        }

        if (input.Count > MaxIntervals)
        {
            errors["intervals"] = [string.Create(CultureInfo.InvariantCulture, $"At most {MaxIntervals} intervals are allowed.")];
            return new AvailabilityCheck([], errors);
        }

        var parsed = new List<(int Index, AvailabilityInterval Interval)>();
        for (var index = 0; index < input.Count; index++)
        {
            if (Parse(input[index], index, window, semesterWeeks, errors) is { } interval)
            {
                parsed.Add((index, interval));
            }
        }

        if (errors.Count == 0)
        {
            CheckOverlaps(parsed, errors);
        }

        return errors.Count > 0
            ? new AvailabilityCheck([], errors)
            : new AvailabilityCheck([.. parsed.Select(p => p.Interval).OrderBy(i => i.Day).ThenBy(i => i.Start).ThenBy(i => i.End).ThenBy(i => i.Kind, StringComparer.Ordinal)], errors);
    }

    /// <summary>Reads an <c>HH:mm</c> time; false for anything else.</summary>
    public static bool TryParseTime(string? value, out TimeOnly time) =>
        TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);

    /// <summary>The time in its API form, <c>HH:mm</c>.</summary>
    public static string Format(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    private static AvailabilityInterval? Parse(
        AvailabilityIntervalDto? dto,
        int index,
        InstitutionalWindow window,
        WeekMask semesterWeeks,
        Dictionary<string, string[]> errors)
    {
        var path = string.Create(CultureInfo.InvariantCulture, $"intervals[{index}]");
        if (dto is null)
        {
            errors[path] = ["An interval is required."];
            return null;
        }

        var before = errors.Count;
        if (dto.Day is < 1 or > 7)
        {
            errors[path + ".day"] = ["The day is an ISO weekday from 1 (Monday) to 7 (Sunday)."];
        }

        if (dto.Kind is null || !AvailabilityKinds.All.Contains(dto.Kind, StringComparer.Ordinal))
        {
            errors[path + ".kind"] = [$"Use one of: {string.Join(", ", AvailabilityKinds.All)}."];
        }

        var startOk = TryParseTime(dto.Start, out var start);
        var endOk = TryParseTime(dto.End, out var end);
        if (!startOk)
        {
            errors[path + ".start"] = ["Use a time as HH:mm."];
        }
        else if (start.Minute % GridMinutes != 0)
        {
            errors[path + ".start"] = [string.Create(CultureInfo.InvariantCulture, $"A time lies on a {GridMinutes}-minute mark.")];
            startOk = false;
        }

        if (!endOk)
        {
            errors[path + ".end"] = ["Use a time as HH:mm."];
        }
        else if (end.Minute % GridMinutes != 0)
        {
            errors[path + ".end"] = [string.Create(CultureInfo.InvariantCulture, $"A time lies on a {GridMinutes}-minute mark.")];
            endOk = false;
        }

        if (startOk && endOk && end <= start)
        {
            errors[path + ".end"] = ["The end is after the start."];
        }
        else if (startOk && endOk && dto.Day is >= 1 and <= 7)
        {
            if (!window.Days.TryGetValue(dto.Day, out var day) || start < day.Start || end > day.End)
            {
                errors[path] = [window.Days.TryGetValue(dto.Day, out var known)
                    ? $"The interval lies outside the hours of the institution on this day, {Format(known.Start)} to {Format(known.End)}."
                    : "The institution has no teaching on this day."];
            }
        }

        WeekMask? mask = null;
        if (dto.WeekMask is { } bits)
        {
            if (bits <= 0)
            {
                errors[path + ".weekMask"] = ["A week mask names at least one week."];
            }
            else
            {
                var candidate = WeekMask.FromInt64(bits);
                if ((candidate.Bits & ~semesterWeeks.Bits) != 0)
                {
                    errors[path + ".weekMask"] = ["A week mask names only the teaching weeks of the semester."];
                }
                else
                {
                    mask = candidate;
                }
            }
        }

        return errors.Count == before ? new AvailabilityInterval(dto.Day, start, end, dto.Kind!, mask) : null;
    }

    private static void CheckOverlaps(List<(int Index, AvailabilityInterval Interval)> parsed, Dictionary<string, string[]> errors)
    {
        for (var i = 0; i < parsed.Count; i++)
        {
            for (var j = i + 1; j < parsed.Count; j++)
            {
                var a = parsed[i].Interval;
                var b = parsed[j].Interval;
                if (a.Day == b.Day
                    && string.Equals(a.Kind, b.Kind, StringComparison.Ordinal)
                    && a.Start < b.End
                    && b.Start < a.End
                    && ((a.WeekMask ?? WeekMask.All).Bits & (b.WeekMask ?? WeekMask.All).Bits) != 0)
                {
                    errors[string.Create(CultureInfo.InvariantCulture, $"intervals[{parsed[j].Index}]")] =
                        [string.Create(CultureInfo.InvariantCulture, $"The interval overlaps interval {parsed[i].Index} of the same kind in time and weeks.")];
                }
            }
        }
    }
}
