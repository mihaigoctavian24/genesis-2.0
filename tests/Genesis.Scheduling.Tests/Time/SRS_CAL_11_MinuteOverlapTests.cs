using Genesis.Scheduling.Time;

namespace Genesis.Scheduling.Tests.Time;

public sealed class SRS_CAL_11_MinuteOverlapTests
{
    [Fact]
    public void SRS_CAL_11_ten_to_11_20_and_11_to_11_50_overlap_by_twenty_minutes_which_is_four_ticks()
    {
        var first = MinuteInterval.FromClock(new TimeOnly(10, 0), 80);
        var second = MinuteInterval.FromClock(new TimeOnly(11, 0), 50);

        first.OverlapMinutes(second).Should().Be(20);

        var (firstStart, firstEnd) = Ticks.FromInterval(first);
        var (secondStart, secondEnd) = Ticks.FromInterval(second);
        (Math.Min(firstEnd, secondEnd) - Math.Max(firstStart, secondStart)).Should().Be(4);
    }

    [Fact]
    public void SRS_CAL_11_tick_10_start_10_00_and_tick_15_start_10_15_map_to_ticks_120_and_123()
    {
        Ticks.FromMinutes(10 * 60).Should().Be(120);
        Ticks.FromMinutes((10 * 60) + 15).Should().Be(123);
        Ticks.ToMinutes(123).Should().Be(615);
    }

    [Fact]
    public void SRS_CAL_11_touching_intervals_have_no_overlap()
    {
        var first = MinuteInterval.FromClock(new TimeOnly(10, 0), 60);
        var second = MinuteInterval.FromClock(new TimeOnly(11, 0), 60);

        first.OverlapMinutes(second).Should().Be(0);
        first.Overlaps(second).Should().BeFalse();
    }

    [Fact]
    public void SRS_CAL_11_a_minute_that_is_not_a_multiple_of_five_is_refused()
    {
        var act = () => Ticks.FromMinutes(512);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void SRS_CAL_11_an_interval_with_an_unaligned_bound_is_refused()
    {
        var act = () => Ticks.FromInterval(new MinuteInterval(503, 600));
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void SRS_CAL_11_a_day_has_288_ticks() => Ticks.FromMinutes(MinuteInterval.MinutesPerDay).Should().Be(288);

    [Fact]
    public void SRS_CAL_11_a_clock_start_with_seconds_is_refused_instead_of_truncated()
    {
        var act = () => MinuteInterval.FromClock(new TimeOnly(10, 0, 30), 60);
        act.Should().Throw<ArgumentException>().WithMessage("10:00:30 is not a whole minute*");
        MinuteInterval.FromClock(new TimeOnly(10, 0), 60).Should().Be(new MinuteInterval(600, 660));
    }
}
