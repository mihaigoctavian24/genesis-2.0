using Genesis.Scheduling.Model;
using Genesis.Scheduling.Tests.Generators;
using Genesis.Scheduling.Tests.Infrastructure;
using Genesis.Scheduling.Time;

namespace Genesis.Scheduling.Tests.Model;

public sealed class TC91_WeekMaskPropertyTests
{
    private static SortedSet<int> Set(WeekMask mask) => [.. mask.Weeks()];

    private static bool Matches(WeekMask actual, IEnumerable<int> expected) => actual.Weeks().SequenceEqual(expected.Order());

    [GenesisProperty]
    public bool PT_01_and_is_set_intersection(WeekMask a, WeekMask b) =>
        Matches(a & b, Set(a).Intersect(Set(b)));

    [GenesisProperty]
    public bool PT_01_or_is_set_union(WeekMask a, WeekMask b) =>
        Matches(a | b, Set(a).Union(Set(b)));

    [GenesisProperty]
    public bool PT_01_except_is_set_difference(WeekMask a, WeekMask b) =>
        Matches(a.Except(b), Set(a).Except(Set(b)));

    [GenesisProperty]
    public bool PT_01_within_is_set_intersection_with_the_universe(WeekMask a, WeekMask universe) =>
        Matches(a.Within(universe), Set(a).Intersect(Set(universe)));

    [GenesisProperty]
    public bool PT_01_complement_is_the_63_weeks_minus_the_set(WeekMask a) =>
        Matches(~a, Enumerable.Range(1, 63).Except(Set(a)));

    [GenesisProperty]
    public bool PT_01_count_is_the_set_size(WeekMask a) => a.Count == Set(a).Count;

    [GenesisProperty]
    public bool PT_01_overlap_agrees_with_a_non_empty_intersection(WeekMask a, WeekMask b) =>
        a.Overlaps(b) == Set(a).Intersect(Set(b)).Any();

    [GenesisProperty]
    public bool PT_01_subset_agrees_with_set_inclusion(WeekMask a, WeekMask b) =>
        a.IsSubsetOf(b) == Set(a).IsSubsetOf(Set(b));

    [GenesisProperty]
    public bool PT_01_conflict_and_severity_are_symmetric(WeekMask a, WeekMask b)
    {
        var interval = new MinuteInterval(600, 680);
        return Overlap.Conflicts(2, interval, a, 2, interval, b) == Overlap.Conflicts(2, interval, b, 2, interval, a)
            && Overlap.Severity(a, b) == Overlap.Severity(b, a);
    }

    [GenesisProperty]
    public bool PT_01_severity_is_the_shared_week_count(WeekMask a, WeekMask b) =>
        Overlap.Severity(a, b) == Set(a).Intersect(Set(b)).Count();

    [GenesisProperty]
    public bool PT_01_contiguous_period_lists_every_week_between_its_ends(ContiguousPeriod period) =>
        Matches(period.Mask, Enumerable.Range(period.First, period.Last - period.First + 1));

    [GenesisProperty]
    public bool PT_01_parity_masks_partition_the_semester(WeekCount weeks) =>
        (WeekMask.Odd(weeks.Value) | WeekMask.Even(weeks.Value)) == WeekMask.Range(1, weeks.Value)
        && !WeekMask.Odd(weeks.Value).Overlaps(WeekMask.Even(weeks.Value));

    [GenesisProperty]
    public bool PT_18_int64_round_trip_is_identity(WeekMask mask) =>
        WeekMask.FromInt64(mask.ToInt64()) == mask && mask.ToInt64() >= 0;

    [GenesisProperty]
    public bool PT_18_single_week_round_trips_through_its_week_number(SingleWeek oneWeek) =>
        oneWeek.Mask.FirstWeek == oneWeek.Week && oneWeek.Mask.Count == 1;
}
