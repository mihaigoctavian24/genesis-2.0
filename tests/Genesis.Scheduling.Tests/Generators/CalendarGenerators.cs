using System.Collections.Immutable;
using System.Globalization;
using FsCheck;
using FsCheck.Fluent;
using Genesis.Scheduling.Calendar;

namespace Genesis.Scheduling.Tests.Generators;

/// <summary>A semester request: start, end (not before the start) and up to four vacation ranges around it.</summary>
public sealed record SemesterCase(DateOnly Start, DateOnly End, ImmutableArray<DateRange> Vacations)
{
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Start:yyyy-MM-dd} ({Start.DayOfWeek})..{End:yyyy-MM-dd} ({End.DayOfWeek}), vacations [")
        + string.Join(", ", Vacations.Select(v => string.Create(CultureInfo.InvariantCulture, $"{v.First:yyyy-MM-dd}..{v.Last:yyyy-MM-dd}")))
        + "]";
}

/// <summary>
/// FsCheck generators for semester dates: starts between 2025 and 2031 with extra weight on Saturday and Sunday,
/// spans from one day to past the 63-week limit, and vacations that may straddle the semester bounds.
/// </summary>
public static class CalendarGenerators
{
    private static readonly DateOnly Epoch = new(2025, 1, 6);

    private static readonly Gen<DateOnly> Starts =
        Gen.Choose(0, 52 * 6).SelectMany(week =>
            Gen.Frequency(
                (5, Gen.Choose(0, 6)),
                (1, Gen.Constant(5)),
                (1, Gen.Constant(6)))
            .Select(offset => Epoch.AddDays((week * 7) + offset)));

    private static readonly Gen<int> Spans =
        Gen.Frequency(
            (3, Gen.Choose(0, 30)),
            (6, Gen.Choose(31, 140)),
            (1, Gen.Choose(141, 460)));

    private static Gen<DateRange> Vacation(DateOnly start, int span) =>
        from offset in Gen.Choose(-14, span + 14)
        from length in Gen.Frequency((3, Gen.Choose(0, 6)), (1, Gen.Choose(7, 25)))
        select new DateRange(start.AddDays(offset), start.AddDays(offset + length));

    public static Gen<SemesterCase> Semesters { get; } =
        from start in Starts
        from span in Spans
        from count in Gen.Frequency((2, Gen.Constant(0)), (5, Gen.Choose(1, 4)))
        from vacations in Vacation(start, span).ListOf(count)
        select new SemesterCase(start, start.AddDays(span), [.. vacations]);

    /// <summary>Fewer vacations first, then a shorter semester.</summary>
    public static IEnumerable<SemesterCase> Shrink(SemesterCase semester)
    {
        for (var i = 0; i < semester.Vacations.Length; i++)
        {
            yield return semester with { Vacations = semester.Vacations.RemoveAt(i) };
        }

        var span = semester.End.DayNumber - semester.Start.DayNumber;
        if (span >= 14)
        {
            yield return semester with { End = semester.Start.AddDays(span / 2) };
        }

        if (span >= 7)
        {
            yield return semester with { End = semester.End.AddDays(-7) };
        }

        if (span >= 1)
        {
            yield return semester with { End = semester.End.AddDays(-1) };
        }
    }
}

/// <summary>Arbitrary instances for the calendar property parameters.</summary>
public static class CalendarArbitraries
{
    public static Arbitrary<SemesterCase> Semesters() => Arb.From(CalendarGenerators.Semesters, CalendarGenerators.Shrink);
}
