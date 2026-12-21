namespace Genesis.Scheduling.Time;

/// <summary>
/// The engine's time unit: a tick is five minutes counted from 00:00. Grids with a tick of 10 or 15 minutes
/// correlate exactly because both are multiples of five.
/// </summary>
public static class Ticks
{
    /// <summary>Minutes in one engine tick.</summary>
    public const int MinutesPerTick = 5;

    /// <summary>Ticks in a day.</summary>
    public const int TicksPerDay = MinuteInterval.MinutesPerDay / MinutesPerTick;

    /// <summary>The tick of a minute of the day.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The minute is outside 0..1440.</exception>
    /// <exception cref="ArgumentException">The minute is not a multiple of five.</exception>
    public static int FromMinutes(int minuteOfDay)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(minuteOfDay);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minuteOfDay, MinuteInterval.MinutesPerDay);
        if (minuteOfDay % MinutesPerTick != 0)
        {
            throw new ArgumentException($"Minute {minuteOfDay} is not a multiple of {MinutesPerTick}.", nameof(minuteOfDay));
        }

        return minuteOfDay / MinutesPerTick;
    }

    /// <summary>The minute of the day at which a tick starts.</summary>
    public static int ToMinutes(int tick)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tick);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(tick, TicksPerDay);
        return tick * MinutesPerTick;
    }

    /// <summary>The half-open tick range [Start, End) of an interval whose bounds are multiples of five minutes.</summary>
    public static (int Start, int End) FromInterval(MinuteInterval interval) => (FromMinutes(interval.Start), FromMinutes(interval.End));
}
