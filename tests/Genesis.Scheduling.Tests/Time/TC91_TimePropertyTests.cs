using Genesis.Scheduling.Model;
using Genesis.Scheduling.Tests.Generators;
using Genesis.Scheduling.Tests.Infrastructure;
using Genesis.Scheduling.Time;

namespace Genesis.Scheduling.Tests.Time;

/// <summary>Properties of the grid start check and of the minute overlap, against explicit models.</summary>
public sealed class TC91_TimePropertyTests
{
    private static int SharedMinutes(MinuteInterval a, MinuteInterval b) =>
        Enumerable.Range(a.Start, a.DurationMinutes).Intersect(Enumerable.Range(b.Start, b.DurationMinutes)).Count();

    [GenesisProperty]
    public bool SRS_CAL_10_can_start_agrees_with_the_window_and_start_list_model(GridQuery gq)
    {
        var (grid, q) = (gq.Grid, gq.Query);
        var start = GridCase.Clock(q.StartMinute).Add(TimeSpan.FromSeconds(q.Seconds));
        var allowed = grid.Starts.IsEmpty ? q.StartMinute % grid.Tick == 0 : grid.Starts.Contains(q.StartMinute);
        var expected = q.Seconds == 0
            && grid.Days.Contains(q.IsoDay)
            && q.Duration > 0
            && allowed
            && q.StartMinute >= grid.WindowStart
            && (long)q.StartMinute + q.Duration <= grid.WindowEnd;
        return grid.Build().CanStart(q.IsoDay, start, q.Duration) == expected;
    }

    [GenesisProperty]
    public bool PT_02_minute_overlap_is_symmetric(MinuteInterval a, MinuteInterval b) =>
        a.Overlaps(b) == b.Overlaps(a) && a.OverlapMinutes(b) == b.OverlapMinutes(a);

    [GenesisProperty]
    public bool PT_02_minute_overlap_agrees_with_the_shared_minute_set(MinuteInterval a, MinuteInterval b)
    {
        var shared = SharedMinutes(a, b);
        return a.OverlapMinutes(b) == shared && a.Overlaps(b) == (shared > 0);
    }

    [GenesisProperty]
    public bool PT_02_conflict_is_symmetric_and_agrees_with_explicit_occupancy(
        SingleWeek dayA, MinuteInterval a, WeekMask maskA, SingleWeek dayB, MinuteInterval b, WeekMask maskB)
    {
        var isoA = ((dayA.Week - 1) % 7) + 1;
        var isoB = ((dayB.Week - 1) % 7) + 1;
        var conflicts = Overlap.Conflicts(isoA, a, maskA, isoB, b, maskB);
        var expected = isoA == isoB && SharedMinutes(a, b) > 0 && maskA.Weeks().Intersect(maskB.Weeks()).Any();
        return conflicts == expected && conflicts == Overlap.Conflicts(isoB, b, maskB, isoA, a, maskA);
    }
}
