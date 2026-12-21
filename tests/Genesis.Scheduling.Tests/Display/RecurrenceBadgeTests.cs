using Genesis.Scheduling.Display;
using Genesis.Scheduling.Model;

namespace Genesis.Scheduling.Tests.Display;

public sealed class RecurrenceBadgeTests
{
    private static readonly WeekMask Full14 = new(0x3FFF);
    private static readonly WeekMask M1 = new(0x007F);
    private static readonly WeekMask M2 = new(0x3F80);

    [Fact]
    public void TC_11_P11_41_every_week_is_weekly_without_a_period()
    {
        RecurrenceBadge.Derive(new WeekMask(0x3FFF), Full14, null, 1)
            .Should().Be(new RecurrenceBadge(BadgeKind.Weekly, null, null, 14, null, false));
    }

    [Fact]
    public void TC_11_P11_41_odd_weeks_are_biweekly_odd()
    {
        RecurrenceBadge.Derive(new WeekMask(0x1555), Full14, null, 1)
            .Should().Be(new RecurrenceBadge(BadgeKind.Biweekly, "odd", null, 7, null, false));
    }

    [Fact]
    public void TC_11_P11_41_the_first_module_is_weekly_with_its_period()
    {
        RecurrenceBadge.Derive(new WeekMask(0x007F), M1, "M1", 1)
            .Should().Be(new RecurrenceBadge(BadgeKind.Weekly, null, "M1", 7, null, false));
    }

    [Fact]
    public void TC_11_P11_41_odd_weeks_of_the_first_module_are_biweekly_odd()
    {
        RecurrenceBadge.Derive(new WeekMask(0x55), M1, "M1", 1)
            .Should().Be(new RecurrenceBadge(BadgeKind.Biweekly, "odd", "M1", 4, null, false));
    }

    [Fact]
    public void TC_11_P11_41_even_weeks_of_the_second_module_are_biweekly_even()
    {
        RecurrenceBadge.Derive(new WeekMask(0x2A80), M2, "M2", 1)
            .Should().Be(new RecurrenceBadge(BadgeKind.Biweekly, "even", "M2", 4, null, false));
    }

    [Fact]
    public void TC_11_P11_41_a_second_meeting_is_doubled()
    {
        RecurrenceBadge.Derive(new WeekMask(0x007F), M1, "M1", 2)
            .Should().Be(new RecurrenceBadge(BadgeKind.Weekly, null, "M1", 7, null, true));
    }

    [Fact]
    public void TC_11_P11_41_one_week_is_single()
    {
        RecurrenceBadge.Derive(new WeekMask(0x40), Full14, null, 1)
            .Should().Be(new RecurrenceBadge(BadgeKind.Single, null, null, 1, 7, false));
    }

    [Fact]
    public void TC_11_P11_41_ten_scattered_weeks_are_custom()
    {
        var mask = WeekMask.FromWeeks([1, 2, 3, 5, 6, 8, 9, 11, 12, 14]);

        RecurrenceBadge.Derive(mask, Full14, null, 1)
            .Should().Be(new RecurrenceBadge(BadgeKind.Custom, null, null, 10, null, false));
    }

    [Fact]
    public void TC_11_a_single_week_equal_to_the_period_is_still_single()
    {
        RecurrenceBadge.Derive(WeekMask.FromWeek(7), WeekMask.FromWeek(7), "ONE", 2)
            .Should().Be(new RecurrenceBadge(BadgeKind.Single, null, null, 1, 7, false));
    }

    [Fact]
    public void TC_11_an_empty_mask_is_custom_with_zero_weeks()
    {
        RecurrenceBadge.Derive(WeekMask.Empty, Full14, null, 1)
            .Should().Be(new RecurrenceBadge(BadgeKind.Custom, null, null, 0, null, false));
    }

    [Fact]
    public void TC_11_a_mask_outside_its_period_is_custom()
    {
        RecurrenceBadge.Derive(new WeekMask(0xFF), M1, "M1", 1)
            .Should().Be(new RecurrenceBadge(BadgeKind.Custom, null, null, 8, null, false));
    }

    [Fact]
    public void TC_11_a_period_of_odd_weeks_only_is_weekly_not_biweekly()
    {
        var odd = WeekMask.FromWeeks([1, 3, 5]);

        RecurrenceBadge.Derive(odd, odd, "ODD", 1)
            .Should().Be(new RecurrenceBadge(BadgeKind.Weekly, null, "ODD", 3, null, false));
    }

    [Fact]
    public void TC_11_week_strip_alternates_for_odd_weeks_without_a_separator()
    {
        var strip = WeekStrip.Derive(new WeekMask(0x1555), 14, null);

        strip.Cells.Should().Equal(Enumerable.Range(1, 14).Select(w => w % 2 == 1));
        strip.ModuleSeparatorAfter.Should().BeNull();
    }

    [Fact]
    public void TC_11_week_strip_puts_the_module_separator_after_week_seven()
    {
        WeekStrip.Derive(new WeekMask(0x7F), 14, "M1").ModuleSeparatorAfter.Should().Be(7);
        WeekStrip.Derive(new WeekMask(0x3F80), 14, "M2").ModuleSeparatorAfter.Should().Be(7);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void TC_11_a_meeting_index_below_one_is_refused(int meeting)
    {
        var act = () => RecurrenceBadge.Derive(M1, M1, "M1", meeting);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void TC_11_a_mask_week_beyond_the_week_count_is_reported_outside_the_strip()
    {
        var mask = WeekMask.FromWeeks([1, 3, 20]);

        WeekStrip.Derive(mask, 14, null).Cells.Should().HaveCount(14);
        WeekStrip.HasWeeksOutside(mask, 14).Should().BeTrue();
        WeekStrip.HasWeeksOutside(mask, 20).Should().BeFalse();
        WeekStrip.HasWeeksOutside(WeekMask.All, 63).Should().BeFalse();
        WeekStrip.HasWeeksOutside(WeekMask.FromWeek(63), 62).Should().BeTrue();
    }

    [Fact]
    public void TC_11_week_strip_has_no_separator_when_no_week_follows_it()
    {
        WeekStrip.Derive(new WeekMask(0x7F), 7, "M1").ModuleSeparatorAfter.Should().BeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(64)]
    public void TC_11_week_strip_refuses_a_week_count_outside_one_to_sixty_three(int weeks)
    {
        var act = () => WeekStrip.Derive(WeekMask.Empty, weeks, null);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
