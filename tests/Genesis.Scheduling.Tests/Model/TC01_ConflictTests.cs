using Genesis.Scheduling.Model;
using Genesis.Scheduling.Time;

namespace Genesis.Scheduling.Tests.Model;

public sealed class TC01_ConflictTests
{
    private const int Tuesday = 2;
    private static readonly MinuteInterval TenToEleven20 = MinuteInterval.FromClock(new TimeOnly(10, 0), 80);

    private static readonly WeekMask Odd = new(0x1555);
    private static readonly WeekMask Even = new(0x2AAA);
    private static readonly WeekMask Full = new(0x3FFF);
    private static readonly WeekMask FirstHalf = new(0x007F);
    private static readonly WeekMask SecondHalf = new(0x3F80);

    private static bool Conflict(WeekMask a, WeekMask b) =>
        Overlap.Conflicts(Tuesday, TenToEleven20, a, Tuesday, TenToEleven20, b);

    [Fact]
    public void TC_01_odd_and_even_weeks_do_not_conflict()
    {
        Conflict(Odd, Even).Should().BeFalse();
        Overlap.Severity(Odd, Even).Should().Be(0);
    }

    [Fact]
    public void TC_01_odd_weeks_and_every_week_conflict_on_seven_weeks()
    {
        Conflict(Odd, Full).Should().BeTrue();
        Overlap.Severity(Odd, Full).Should().Be(7);
    }

    [Fact]
    public void TC_01_first_and_second_half_do_not_conflict() => Conflict(FirstHalf, SecondHalf).Should().BeFalse();

    [Fact]
    public void TC_01_first_half_and_every_week_conflict_on_seven_weeks()
    {
        Conflict(FirstHalf, Full).Should().BeTrue();
        Overlap.Severity(FirstHalf, Full).Should().Be(7);
    }

    [Fact]
    public void TC_01_a_different_iso_day_never_conflicts() =>
        Overlap.Conflicts(2, TenToEleven20, Full, 3, TenToEleven20, Full).Should().BeFalse();

    [Fact]
    public void TC_01_touching_intervals_do_not_conflict() =>
        Overlap.Conflicts(Tuesday, TenToEleven20, Full, Tuesday, new MinuteInterval(680, 760), Full).Should().BeFalse();

    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    public void TC_01_iso_day_is_validated(int day)
    {
        var act = () => Overlap.Conflicts(day, TenToEleven20, Full, Tuesday, TenToEleven20, Full);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void SRS_CAL_11_overlap_is_measured_in_minutes()
    {
        var a = MinuteInterval.FromClock(new TimeOnly(10, 0), 80);
        var b = new MinuteInterval(660, 710);
        a.Overlaps(b).Should().BeTrue();
        a.OverlapMinutes(b).Should().Be(20);
        b.OverlapMinutes(a).Should().Be(20);
    }

    [Fact]
    public void SRS_CAL_11_touching_intervals_share_no_minute()
    {
        var a = MinuteInterval.FromClock(new TimeOnly(10, 0), 80);
        var b = MinuteInterval.FromClock(new TimeOnly(11, 20), 80);
        a.Overlaps(b).Should().BeFalse();
        a.OverlapMinutes(b).Should().Be(0);
    }

    [Theory]
    [InlineData(600, 600)]
    [InlineData(-5, 10)]
    [InlineData(0, 1441)]
    [InlineData(700, 600)]
    public void SRS_CAL_11_invalid_intervals_are_refused(int start, int end)
    {
        var act = () => new MinuteInterval(start, end);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void SRS_CAL_11_clock_time_converts_to_minutes()
    {
        var interval = MinuteInterval.FromClock(new TimeOnly(8, 30), 80);
        interval.Start.Should().Be(510);
        interval.End.Should().Be(590);
        interval.DurationMinutes.Should().Be(80);
    }
}
