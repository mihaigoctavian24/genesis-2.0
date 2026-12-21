using System.Collections.Immutable;
using System.Globalization;
using Genesis.Scheduling.Model;

namespace Genesis.Scheduling.Calendar;

/// <summary>
/// Proposes the teaching weeks of a semester from its dates and vacations: candidate weeks start on the Monday of the
/// semester's first ISO week, a week is kept only when at least one of its Monday to Friday lies inside
/// [start, end] and is not vacation, and kept weeks are numbered 1..N. A semester that starts on a weekend therefore
/// begins with the following week. All work is arithmetic on day numbers and clamped ranges; vacations are never
/// enumerated day by day.
/// </summary>
public static class WeekProposal
{
    /// <summary>Most vacation ranges a request may carry.</summary>
    public const int MaxVacationRanges = 64;

    /// <summary>Longest semester span in days (ten years); longer spans cannot be a semester of at most 63 weeks.</summary>
    public const int MaxSpanDays = 3660;

    private const int WeekDays = 7;
    private const int TeachingDays = 5;

    /// <summary>Computes the proposal; never throws on request data.</summary>
    public static WeekProposalResult Propose(DateOnly start, DateOnly end, IReadOnlyList<DateRange> vacations)
    {
        ArgumentNullException.ThrowIfNull(vacations);

        if (end < start)
        {
            return WeekProposalResult.InvalidInput("end: must not be before start");
        }

        if (vacations.Count > MaxVacationRanges)
        {
            return WeekProposalResult.InvalidInput(
                $"vacations: {vacations.Count.ToString(CultureInfo.InvariantCulture)} ranges exceed the maximum of {MaxVacationRanges.ToString(CultureInfo.InvariantCulture)}");
        }

        var startDay = start.DayNumber;
        var endDay = end.DayNumber;
        if ((long)endDay - startDay + 1 > MaxSpanDays)
        {
            return WeekProposalResult.TooManyWeeks($"The semester spans more than {MaxSpanDays.ToString(CultureInfo.InvariantCulture)} days");
        }

        var merged = Merge(vacations);
        var weeks = ImmutableArray.CreateBuilder<ProposedWeek>();
        var noTeaching = ImmutableArray.CreateBuilder<DateOnly>();

        for (var monday = startDay - IsoOffset(start); monday <= endDay; monday += WeekDays)
        {
            if (!HasTeachingWeekday(merged, monday, startDay, endDay))
            {
                continue;
            }

            if (weeks.Count == WeekMask.MaxWeeks)
            {
                return WeekProposalResult.TooManyWeeks($"The semester has more than {WeekMask.MaxWeeks.ToString(CultureInfo.InvariantCulture)} teaching weeks");
            }

            weeks.Add(new ProposedWeek(weeks.Count + 1, DateOnly.FromDayNumber(monday)));
            CollectNoTeachingDays(merged, Math.Max(monday, startDay), Math.Min(monday + WeekDays - 1, endDay), noTeaching);
        }

        return weeks.Count == 0
            ? WeekProposalResult.InvalidInput("vacations: the semester has no weekday outside the vacations")
            : WeekProposalResult.Ok(weeks.ToImmutable(), noTeaching.ToImmutable());
    }

    /// <summary>True when a weekday of the week of <paramref name="monday"/> lies inside [startDay, endDay] and is not vacation.</summary>
    private static bool HasTeachingWeekday((int First, int Last)[] merged, int monday, int startDay, int endDay)
    {
        var from = Math.Max(monday, startDay);
        var to = Math.Min(monday + TeachingDays - 1, endDay);
        return to >= from && CoveredDays(merged, from, to) < to - from + 1;
    }

    private static int IsoOffset(DateOnly date) => ((int)date.DayOfWeek + 6) % WeekDays;

    private static (int First, int Last)[] Merge(IReadOnlyList<DateRange> vacations)
    {
        var ranges = vacations.Select(range => (First: range.First.DayNumber, Last: range.Last.DayNumber)).OrderBy(range => range.First).ToArray();
        var merged = new List<(int First, int Last)>(ranges.Length);
        foreach (var range in ranges)
        {
            if (merged.Count > 0 && range.First <= merged[^1].Last + 1)
            {
                merged[^1] = (merged[^1].First, Math.Max(merged[^1].Last, range.Last));
            }
            else
            {
                merged.Add(range);
            }
        }

        return [.. merged];
    }

    private static int CoveredDays((int First, int Last)[] merged, int from, int to)
    {
        var covered = 0;
        foreach (var (first, last) in merged)
        {
            var overlap = Math.Min(last, to) - Math.Max(first, from) + 1;
            if (overlap > 0)
            {
                covered += overlap;
            }
        }

        return covered;
    }

    private static void CollectNoTeachingDays((int First, int Last)[] merged, int from, int to, ImmutableArray<DateOnly>.Builder days)
    {
        foreach (var (first, last) in merged)
        {
            for (var day = Math.Max(first, from); day <= Math.Min(last, to); day++)
            {
                days.Add(DateOnly.FromDayNumber(day));
            }
        }
    }
}
