using System.Globalization;
using System.Text.Json;
using Genesis.Contracts.Calendar;
using Genesis.Scheduling.Time;

namespace Genesis.Api.Modules.Calendar.Application;

/// <summary>A time grid that passed the domain validation, in the form the table stores.</summary>
/// <param name="TickMinutes">5, 10 or 15.</param>
/// <param name="DayWindowJson">The <c>day_window</c> object: <c>{"1": ["08:30", "19:20"], ...}</c> in ISO weekday order.</param>
/// <param name="StartTimesJson">The <c>start_times</c> array: <c>["08:30", ...]</c> in the order given.</param>
internal sealed record ValidGrid(int TickMinutes, string DayWindowJson, string StartTimesJson);

/// <summary>
/// Maps a time grid between the API form (<c>HH:mm</c> strings, windows as <c>{start, end}</c>), the stored JSON (windows as a
/// two-element array, exactly as the seeded rows) and <see cref="TimeGrid"/>, whose <c>Create</c> is the single validator
/// (D-16). Stored JSON is read with a depth limit so a corrupt row cannot exhaust the parser.
/// </summary>
internal static class TimeGridJson
{
    /// <summary>Most day entries a request may carry; the ISO weekdays are 1 to 7.</summary>
    public const int MaxDays = 7;

    private const string TimeFormat = "HH:mm";

    private static readonly JsonDocumentOptions ParseOptions = new() { MaxDepth = 8 };

    /// <summary>
    /// Validates a grid definition from its API form. The result carries the stored JSON, or the field errors keyed like the
    /// request (<c>tickMinutes</c>, <c>dayWindow[8]</c>, <c>dayWindow[1].start</c>, <c>startTimes[2]</c>).
    /// </summary>
    public static (ValidGrid? Grid, Dictionary<string, string[]> Errors) Validate(
        int tickMinutes,
        IReadOnlyDictionary<string, DayWindowDto>? dayWindow,
        IReadOnlyList<string>? startTimes)
    {
        var errors = new FieldErrors();
        var windows = new Dictionary<int, DayWindow>();
        var starts = new List<TimeOnly>();

        if (dayWindow is null)
        {
            errors.Add("dayWindow", "The windows of the teaching days are required.");
        }
        else if (dayWindow.Count > MaxDays)
        {
            errors.Add("dayWindow", string.Create(CultureInfo.InvariantCulture, $"At most {MaxDays} days can be declared."));
        }
        else
        {
            ParseWindows(dayWindow, windows, errors);
        }

        if (startTimes is null)
        {
            errors.Add("startTimes", "The list of start times is required; it may be empty.");
        }
        else if (startTimes.Count > Genesis.Scheduling.Time.TimeGrid.MaxStartTimes)
        {
            errors.Add("startTimes", string.Create(CultureInfo.InvariantCulture, $"At most {Genesis.Scheduling.Time.TimeGrid.MaxStartTimes} start times are allowed."));
        }
        else
        {
            ParseStarts(startTimes, starts, errors);
        }

        if (errors.IsEmpty)
        {
            var created = Genesis.Scheduling.Time.TimeGrid.Create(tickMinutes, windows, starts);
            foreach (var message in created.Errors)
            {
                errors.AddDomain(message);
            }

            if (created.Grid is { } grid)
            {
                return (new ValidGrid(tickMinutes, Serialize(DayWindowOf(grid)), Serialize(starts.Select(Format))), []);
            }
        }

        return (null, errors.ToDictionary());
    }

    /// <summary>Minutes of the widest day window; a window that cannot be read counts 0, and 0 is the answer when there is none.</summary>
    public static int WidestWindowMinutes(IReadOnlyDictionary<string, DayWindowDto>? windows) =>
        windows?.Values
            .Where(w => w is not null)
            .Select(w => TimeOnly.TryParseExact(w.Start, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)
                && TimeOnly.TryParseExact(w.End, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end)
                    ? (int)(end - start).TotalMinutes
                    : 0)
            .DefaultIfEmpty(0)
            .Max() ?? 0;

    /// <summary>The API form of a stored grid row. Throws <see cref="InvalidDataException"/> when the stored JSON is not the expected shape.</summary>
    public static (IReadOnlyDictionary<string, DayWindowDto> DayWindow, IReadOnlyList<string> StartTimes) ToApi(string dayWindowJson, string startTimesJson)
    {
        try
        {
            using var windowsDocument = JsonDocument.Parse(dayWindowJson, ParseOptions);
            var windows = new SortedDictionary<string, DayWindowDto>(StringComparer.Ordinal);
            foreach (var day in windowsDocument.RootElement.EnumerateObject())
            {
                var pair = day.Value;
                if (pair.ValueKind != JsonValueKind.Array || pair.GetArrayLength() != 2)
                {
                    throw new InvalidDataException("A stored day window is not a [start, end] pair.");
                }

                windows[day.Name] = new DayWindowDto(pair[0].GetString() ?? string.Empty, pair[1].GetString() ?? string.Empty);
            }

            using var startsDocument = JsonDocument.Parse(startTimesJson, ParseOptions);
            var starts = startsDocument.RootElement.EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToList();
            return (windows, starts);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            throw new InvalidDataException("A stored time grid is not in the expected JSON shape.", exception);
        }
    }

    /// <summary>
    /// The grid a stored row describes, or null when a window or a start time cannot be read or the definition is not valid.
    /// Throws <see cref="InvalidDataException"/> when the stored JSON is not the expected shape.
    /// </summary>
    public static Genesis.Scheduling.Time.TimeGrid? ToGrid(int tickMinutes, string dayWindowJson, string startTimesJson)
    {
        var (dayWindow, startTimes) = ToApi(dayWindowJson, startTimesJson);
        var windows = new Dictionary<int, DayWindow>();
        foreach (var (key, value) in dayWindow)
        {
            if (!int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var day) || !TryTime(value.Start, out var start) || !TryTime(value.End, out var end))
            {
                return null;
            }

            windows[day] = new DayWindow(start, end);
        }

        var starts = new List<TimeOnly>();
        foreach (var text in startTimes)
        {
            if (!TryTime(text, out var time))
            {
                return null;
            }

            starts.Add(time);
        }

        return Genesis.Scheduling.Time.TimeGrid.Create(tickMinutes, windows, starts).Grid;
    }

    private static void ParseWindows(IReadOnlyDictionary<string, DayWindowDto> dayWindow, Dictionary<int, DayWindow> windows, FieldErrors errors)
    {
        foreach (var (key, value) in dayWindow)
        {
            var path = $"dayWindow[{key}]";
            if (!int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var day) || day.ToString(CultureInfo.InvariantCulture) != key)
            {
                errors.Add(path, "A day key is the ISO weekday number, 1 (Monday) to 7 (Sunday).");
            }
            else if (value is null)
            {
                errors.Add(path, "A day needs a start and an end.");
            }
            else
            {
                var startOk = TryTime(value.Start, out var start);
                var endOk = TryTime(value.End, out var end);
                if (!startOk)
                {
                    errors.Add(path + ".start", "A time is written HH:mm, from 00:00 to 23:59.");
                }

                if (!endOk)
                {
                    errors.Add(path + ".end", "A time is written HH:mm, from 00:00 to 23:59.");
                }

                if (startOk && endOk)
                {
                    windows[day] = new DayWindow(start, end);
                }
            }
        }
    }

    private static void ParseStarts(IReadOnlyList<string> startTimes, List<TimeOnly> starts, FieldErrors errors)
    {
        for (var i = 0; i < startTimes.Count; i++)
        {
            if (TryTime(startTimes[i], out var time))
            {
                starts.Add(time);
            }
            else
            {
                errors.Add(string.Create(CultureInfo.InvariantCulture, $"startTimes[{i}]"), "A time is written HH:mm, from 00:00 to 23:59.");
            }
        }
    }

    private static bool TryTime(string? text, out TimeOnly time) =>
        TimeOnly.TryParseExact(text, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);

    private static string Format(TimeOnly time) => time.ToString(TimeFormat, CultureInfo.InvariantCulture);

    private static SortedDictionary<string, string[]> DayWindowOf(Genesis.Scheduling.Time.TimeGrid grid)
    {
        var result = new SortedDictionary<string, string[]>(StringComparer.Ordinal);
        for (var day = 1; day <= MaxDays; day++)
        {
            if (grid.WindowOf(day) is { } window)
            {
                result[day.ToString(CultureInfo.InvariantCulture)] = [Format(window.Start), Format(window.End)];
            }
        }

        return result;
    }

    private static string Serialize<T>(T value) => JsonSerializer.Serialize(value);

    /// <summary>Field errors, several messages per key.</summary>
    private sealed class FieldErrors
    {
        private readonly SortedDictionary<string, List<string>> _errors = new(StringComparer.Ordinal);

        public bool IsEmpty => _errors.Count == 0;

        public void Add(string key, string message)
        {
            if (!_errors.TryGetValue(key, out var list))
            {
                _errors[key] = list = [];
            }

            list.Add(message);
        }

        // The domain reports "member: what is wrong"; the member becomes the key.
        public void AddDomain(string message)
        {
            var split = message.IndexOf(": ", StringComparison.Ordinal);
            if (split > 0)
            {
                Add(message[..split], message[(split + 2)..]);
            }
            else
            {
                Add("grid", message);
            }
        }

        public Dictionary<string, string[]> ToDictionary() => _errors.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
    }
}
