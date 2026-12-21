using System.Globalization;

namespace Genesis.Scheduling.Time;

/// <summary>A half-open interval [Start, End) of minutes of the day, 0 &lt;= Start &lt; End &lt;= 1440.</summary>
public readonly record struct MinuteInterval
{
    /// <summary>Minutes in a day.</summary>
    public const int MinutesPerDay = 1440;

    /// <summary>Creates the interval, validating its bounds.</summary>
    public MinuteInterval(int start, int end)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(end, MinutesPerDay);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(start, end);
        Start = start;
        End = end;
    }

    /// <summary>First minute, inclusive.</summary>
    public int Start { get; }

    /// <summary>Last minute, exclusive.</summary>
    public int End { get; }

    /// <summary>Length in minutes.</summary>
    public int DurationMinutes => End - Start;

    /// <summary>Builds the interval that starts at a clock time and lasts the given minutes.</summary>
    /// <exception cref="ArgumentException"><paramref name="start"/> is not a whole minute.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The interval does not fit within the day.</exception>
    public static MinuteInterval FromClock(TimeOnly start, int durationMinutes)
    {
        if (start.Ticks % TimeSpan.TicksPerMinute != 0)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"{start:HH:mm:ss.FFFFFFF} is not a whole minute."), nameof(start));
        }

        var from = (start.Hour * 60) + start.Minute;
        return new MinuteInterval(from, from + durationMinutes);
    }

    /// <summary>True when the two intervals share at least one minute (touching intervals do not).</summary>
    public bool Overlaps(MinuteInterval other) => Start < other.End && other.Start < End;

    /// <summary>Number of minutes the two intervals share; zero when they do not overlap.</summary>
    public int OverlapMinutes(MinuteInterval other) => Math.Max(0, Math.Min(End, other.End) - Math.Max(Start, other.Start));
}
