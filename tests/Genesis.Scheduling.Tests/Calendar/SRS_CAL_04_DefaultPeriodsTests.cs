using Genesis.Scheduling.Calendar;
using Genesis.Scheduling.Model;

namespace Genesis.Scheduling.Tests.Calendar;

public sealed class SRS_CAL_04_DefaultPeriodsTests
{
    [Fact]
    public void SRS_CAL_04_fourteen_weeks_give_full_first_half_and_second_half()
    {
        var periods = DefaultPeriods.For(14);

        periods.Select(period => period.Code).Should().Equal("FULL", "M1", "M2");
        periods.Select(period => period.Mask.Bits).Should().Equal(0x3FFFUL, 0x007FUL, 0x3F80UL);
        periods.Select(period => (period.FirstWeek, period.LastWeek)).Should().Equal((1, 14), (1, 7), (8, 14));
    }

    [Fact]
    public void SRS_CAL_04_seven_weeks_have_no_second_half()
    {
        var periods = DefaultPeriods.For(7);

        periods.Select(period => period.Code).Should().Equal("FULL", "M1");
        periods.Select(period => period.Mask.Bits).Should().Equal(0x7FUL, 0x7FUL);
    }

    [Fact]
    public void SRS_CAL_04_eight_weeks_give_a_one_week_second_half()
    {
        var m2 = DefaultPeriods.For(8).Single(period => period.Code == "M2");

        m2.Mask.Should().Be(WeekMask.FromWeek(8));
    }

    [Fact]
    public void SRS_CAL_04_ten_weeks_end_the_second_half_at_week_10()
    {
        var m2 = DefaultPeriods.For(10).Single(period => period.Code == "M2");

        m2.Mask.Bits.Should().Be(0x0380UL);
        m2.LastWeek.Should().Be(10);
    }

    [Fact]
    public void SRS_CAL_04_sixteen_weeks_cap_the_second_half_at_week_14()
    {
        DefaultPeriods.For(16).Single(period => period.Code == "M2").LastWeek.Should().Be(14);
    }

    [Fact]
    public void SRS_CAL_04_an_untouched_default_follows_the_week_count()
    {
        DefaultPeriods.IsDefaultDefinition("M2", new WeekMask(0x3F80), 14).Should().BeTrue();
        DefaultPeriods.IsDefaultDefinition("M2", new WeekMask(0x0380), 14).Should().BeFalse();
        DefaultPeriods.IsDefaultDefinition("M2", new WeekMask(0x0380), 10).Should().BeTrue();
        DefaultPeriods.IsDefaultDefinition("FULL", new WeekMask(0x3FFF), 14).Should().BeTrue();
    }

    [Fact]
    public void SRS_CAL_04_unknown_codes_and_missing_periods_are_not_defaults()
    {
        DefaultPeriods.IsDefaultDefinition("X1", new WeekMask(0x7F), 14).Should().BeFalse();
        DefaultPeriods.IsDefaultDefinition("M2", new WeekMask(0x80), 7).Should().BeFalse();
        DefaultPeriods.IsDefaultDefinition("FULL", new WeekMask(0x1), 0).Should().BeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(64)]
    public void SRS_CAL_04_a_week_count_outside_1_to_63_is_refused(int count)
    {
        var act = () => DefaultPeriods.For(count);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
