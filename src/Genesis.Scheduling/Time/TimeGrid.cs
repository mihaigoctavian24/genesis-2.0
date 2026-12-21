using System.Collections.Immutable;
using System.Globalization;

namespace Genesis.Scheduling.Time;

/// <summary>
/// A time grid: the tick length, the window of each teaching day (ISO 1 = Monday .. 7 = Sunday) and the
/// allowed start times. An empty start list means any tick-aligned start inside the window.
/// </summary>
public sealed class TimeGrid
{
    /// <summary>Most start times a grid may declare.</summary>
    public const int MaxStartTimes = 288;

    private static readonly int[] AllowedTicks = [5, 10, 15];

    private readonly DayWindow?[] _windows;
    private readonly HashSet<int> _startMinutes;

    private TimeGrid(int tickMinutes, DayWindow?[] windows, ImmutableArray<TimeOnly> startTimes)
    {
        TickMinutes = tickMinutes;
        _windows = windows;
        StartTimes = startTimes;
        _startMinutes = [.. startTimes.Select(Minutes)];
    }

    /// <summary>Length of the grid's own tick in minutes (5, 10 or 15).</summary>
    public int TickMinutes { get; }

    /// <summary>The declared start times in the order given; empty when any aligned start is allowed.</summary>
    public ImmutableArray<TimeOnly> StartTimes { get; }

    /// <summary>The window of an ISO day, or null when the day is not declared.</summary>
    public DayWindow? WindowOf(int isoDay) => isoDay is >= 1 and <= 7 ? _windows[isoDay] : null;

    /// <summary>Validates a definition and builds the grid, or returns the errors.</summary>
    public static TimeGridResult Create(
        int tickMinutes,
        IReadOnlyDictionary<int, DayWindow> windows,
        IReadOnlyList<TimeOnly> startTimes)
    {
        ArgumentNullException.ThrowIfNull(windows);
        ArgumentNullException.ThrowIfNull(startTimes);
        var errors = ImmutableArray.CreateBuilder<string>();

        if (!AllowedTicks.Contains(tickMinutes))
        {
            errors.Add($"tickMinutes: {tickMinutes} is not one of 5, 10, 15");
        }

        var slots = new DayWindow?[8];
        foreach (var (day, window) in windows.OrderBy(pair => pair.Key))
        {
            if (day is < 1 or > 7)
            {
                errors.Add($"dayWindow[{day.ToString(CultureInfo.InvariantCulture)}]: day must be between 1 and 7 (ISO, Monday = 1)");
            }
            else if (!IsWholeMinute(window.Start) || !IsWholeMinute(window.End))
            {
                errors.Add($"dayWindow[{day.ToString(CultureInfo.InvariantCulture)}]: bounds {window.Start.ToString("HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture)}-{window.End.ToString("HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture)} must be whole minutes");
            }
            else if (!window.IsValid)
            {
                errors.Add($"dayWindow[{day.ToString(CultureInfo.InvariantCulture)}]: start {Format(window.Start)} is not before end {Format(window.End)}");
            }
            else
            {
                slots[day] = window;
            }
        }

        if (windows.Count == 0)
        {
            errors.Add("dayWindow: at least one day must be declared");
        }

        if (startTimes.Count > MaxStartTimes)
        {
            errors.Add($"startTimes: {startTimes.Count.ToString(CultureInfo.InvariantCulture)} entries exceed the maximum of {MaxStartTimes.ToString(CultureInfo.InvariantCulture)}");
        }
        else
        {
            ValidateStartTimes(tickMinutes, slots, startTimes, errors);
        }

        return errors.Count > 0
            ? TimeGridResult.Failure(errors.ToImmutable())
            : TimeGridResult.Success(new TimeGrid(tickMinutes, slots, [.. startTimes]));
    }

    /// <summary>
    /// True when a session of the given length may start at <paramref name="start"/> on the ISO day: the day is
    /// declared, the start is allowed, and the session ends no later than the window end.
    /// </summary>
    public bool CanStart(int isoDay, TimeOnly start, int durationMinutes)
    {
        if (durationMinutes is <= 0 or > MinuteInterval.MinutesPerDay || WindowOf(isoDay) is not { } window || !IsWholeMinute(start))
        {
            return false;
        }

        var startMinute = Minutes(start);
        var allowed = _startMinutes.Count == 0 ? startMinute % TickMinutes == 0 : _startMinutes.Contains(startMinute);
        return allowed && startMinute >= Minutes(window.Start) && durationMinutes <= Minutes(window.End) - startMinute;
    }

    private static void ValidateStartTimes(int tickMinutes, DayWindow?[] slots, IReadOnlyList<TimeOnly> startTimes, ImmutableArray<string>.Builder errors)
    {
        var seen = new HashSet<int>();
        for (var i = 0; i < startTimes.Count; i++)
        {
            var start = startTimes[i];
            var label = $"startTimes[{i.ToString(CultureInfo.InvariantCulture)}]";
            if (!IsWholeMinute(start))
            {
                errors.Add($"{label}: {start.ToString("HH:mm:ss", CultureInfo.InvariantCulture)} must be a whole minute");
                continue;
            }

            var minute = Minutes(start);
            if (!seen.Add(minute))
            {
                errors.Add($"{label}: {Format(start)} is a duplicate");
            }

            if (AllowedTicks.Contains(tickMinutes) && minute % tickMinutes != 0)
            {
                errors.Add($"{label}: {Format(start)} is not aligned to the {tickMinutes.ToString(CultureInfo.InvariantCulture)}-minute tick");
            }

            if (!slots.Any(window => window is { } w && minute >= Minutes(w.Start) && minute < Minutes(w.End)))
            {
                errors.Add($"{label}: {Format(start)} is outside every day window");
            }
        }
    }

    private static bool IsWholeMinute(TimeOnly time) => time.Ticks % TimeSpan.TicksPerMinute == 0;

    private static int Minutes(TimeOnly time) => (time.Hour * 60) + time.Minute;

    private static string Format(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);
}
