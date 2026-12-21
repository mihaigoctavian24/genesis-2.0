using System.Collections.Immutable;
using System.Globalization;
using FsCheck;
using FsCheck.Fluent;
using Genesis.Scheduling.Time;

namespace Genesis.Scheduling.Tests.Generators;

/// <summary>A valid grid definition: tick, one window shared by the declared days, and an optional start list (minutes).</summary>
public sealed record GridCase(int Tick, ImmutableArray<int> Days, int WindowStart, int WindowEnd, ImmutableArray<int> Starts)
{
    public TimeGrid Build()
    {
        var window = new DayWindow(Clock(WindowStart), Clock(WindowEnd));
        var result = TimeGrid.Create(Tick, Days.ToDictionary(day => day, _ => window), [.. Starts.Select(Clock)]);
        return result.Grid ?? throw new InvalidOperationException(string.Join("; ", result.Errors));
    }

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"tick {Tick}, days [{string.Join(",", Days)}], window {WindowStart}..{WindowEnd}, starts [{string.Join(",", Starts)}]");

    public static TimeOnly Clock(int minute) => TimeOnly.MinValue.AddMinutes(minute);
}

/// <summary>A CanStart query: ISO day (0..8), start minute, extra seconds (non-zero means not a whole minute) and duration.</summary>
public sealed record StartQuery(int IsoDay, int StartMinute, int Seconds, int Duration);

/// <summary>A grid and a query against it.</summary>
public sealed record GridQuery(GridCase Grid, StartQuery Query);

/// <summary>FsCheck generators for the time model: valid grids, start queries biased to the window edges, minute intervals.</summary>
public static class TimeGenerators
{
    private const int LastClockMinute = (23 * 60) + 55;

    public static Gen<GridCase> Grids { get; } =
        from tick in Gen.Elements(5, 10, 15)
        from days in Gen.SubListOf(Enumerable.Range(1, 7)).Where(d => d.Count > 0)
        from first in Gen.Choose(0, (LastClockMinute / tick) - 1)
        from last in Gen.Choose(first + 1, LastClockMinute / tick)
        from starts in Gen.Frequency(
            (1, Gen.Constant(new List<int>())),
            (2, Gen.SubListOf(Enumerable.Range(first, last - first).Select(t => t * tick))))
        select new GridCase(tick, [.. days], first * tick, last * tick, [.. starts]);

    private static Gen<int> Durations { get; } =
        Gen.Frequency(
            (6, Gen.Choose(1, 300)),
            (1, Gen.Choose(-5, 0)),
            (1, Gen.Elements(MinuteInterval.MinutesPerDay, MinuteInterval.MinutesPerDay + 1, int.MaxValue - 1, int.MaxValue)));

    private static Gen<StartQuery> Queries(GridCase grid) =>
        from day in Gen.Frequency((6, Gen.Elements(grid.Days.ToArray())), (1, Gen.Choose(0, 8)))
        from start in Gen.Frequency(
            (3, grid.Starts.IsEmpty ? Gen.Choose(grid.WindowStart, grid.WindowEnd) : Gen.Elements(grid.Starts.ToArray())),
            (1, Gen.Choose(0, (24 * 60) - 1)))
        from seconds in Gen.Frequency((9, Gen.Constant(0)), (1, Gen.Choose(1, 59)))
        from duration in Gen.Frequency((4, Durations), (1, Gen.Constant(grid.WindowEnd - start)), (1, Gen.Constant(grid.WindowEnd - start + 1)))
        select new StartQuery(day, start, seconds, duration);

    public static Gen<GridQuery> GridQueries { get; } =
        Grids.SelectMany(grid => Queries(grid).Select(query => new GridQuery(grid, query)));

    /// <summary>Intervals biased to short lengths so that touching and nested pairs are common.</summary>
    public static Gen<MinuteInterval> Intervals { get; } =
        Gen.Frequency(
            (4, Gen.Choose(0, (24 * 60) - 1).SelectMany(start =>
                Gen.Choose(start + 1, Math.Min(MinuteInterval.MinutesPerDay, start + 240)).Select(end => new MinuteInterval(start, end)))),
            (1, Gen.Choose(0, 47).SelectMany(a => Gen.Choose(a + 1, 48).Select(b => new MinuteInterval(a * 30, b * 30)))));

    /// <summary>Smaller intervals: moved to minute 0, then one minute shorter at either end.</summary>
    public static IEnumerable<MinuteInterval> ShrinkInterval(MinuteInterval interval)
    {
        if (interval.Start > 0)
        {
            yield return new MinuteInterval(0, interval.DurationMinutes);
        }

        if (interval.DurationMinutes > 1)
        {
            yield return new MinuteInterval(interval.Start, interval.End - 1);
            yield return new MinuteInterval(interval.Start + 1, interval.End);
        }
    }
}

/// <summary>Arbitrary instances for the time property parameters.</summary>
public static class TimeArbitraries
{
    public static Arbitrary<GridQuery> GridQueries() => TimeGenerators.GridQueries.ToArbitrary();

    public static Arbitrary<MinuteInterval> Intervals() => Arb.From(TimeGenerators.Intervals, TimeGenerators.ShrinkInterval);
}
