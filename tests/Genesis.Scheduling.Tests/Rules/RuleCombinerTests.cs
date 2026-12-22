using Genesis.Scheduling.Rules;
using static Genesis.Scheduling.Tests.Rules.RuleTestSupport;

namespace Genesis.Scheduling.Tests.Rules;

public sealed class RuleCombinerTests
{
    [Fact]
    public void SRS_RUL_05_max_hours_6_and_5_from_two_faculties_combine_to_5_with_both_sources()
    {
        var combined = RuleCombiner.Combine([
            Rule(1, FacultyA, new RuleParameters.MaxHoursPerDay(6)),
            Rule(2, FacultyB, new RuleParameters.MaxHoursPerDay(5)),
        ]);

        combined.Hard.MaxHoursPerDay!.Value.Should().Be(5);
        combined.Hard.MaxHoursPerDay.RuleIds.Should().Equal(Id(1), Id(2));
    }

    [Fact]
    public void SRS_RUL_05_days_off_of_two_faculties_are_united()
    {
        var combined = RuleCombiner.Combine([
            Rule(1, FacultyA, new RuleParameters.DayOff(1)),
            Rule(2, FacultyB, new RuleParameters.DayOff(5)),
            Rule(3, FacultyB, new RuleParameters.FreeDay(1)),
        ]);

        combined.Hard.DaysOff.Select(d => d.Day).Should().Equal(1, 5);
        combined.Hard.DaysOff[0].RuleIds.Should().Equal(Id(1), Id(3));
    }

    [Fact]
    public void SRS_RUL_05_fixed_days_are_the_allowed_days_and_two_faculties_intersect_them()
    {
        // CR-C-01: fixed_day means "only on these days" (docs/03 §7, the engine domain D_s), so the stricter set wins.
        var combined = RuleCombiner.Combine([
            Rule(1, FacultyA, new RuleParameters.FixedDays([1, 2, 3])),
            Rule(2, FacultyB, new RuleParameters.FixedDays([2, 3, 4])),
        ]);

        combined.Hard.FixedDays.Select(d => d.Day).Should().Equal(2, 3);
        combined.Hard.FixedDays.Should().OnlyContain(d => d.RuleIds.SequenceEqual(new[] { Id(1), Id(2) }));
        combined.Hard.FixedDayRuleIds.Should().Equal(Id(1), Id(2));
    }

    [Fact]
    public void SRS_RUL_05_fixed_days_that_share_no_day_leave_no_allowed_day()
    {
        var combined = RuleCombiner.Combine([
            Rule(1, FacultyA, new RuleParameters.FixedDays([1])),
            Rule(2, FacultyB, new RuleParameters.FixedDays([3])),
        ]);

        combined.Hard.FixedDays.Should().BeEmpty();
        combined.Hard.FixedDayRuleIds.Should().Equal(Id(1), Id(2));
        combined.Hard.Should().NotBe(ConstraintSet.Empty);
    }

    [Fact]
    public void SRS_RUL_05_allowed_windows_are_intersected()
    {
        var combined = RuleCombiner.Combine([
            Rule(1, FacultyA, new RuleParameters.AllowedWindow([1, 2, 3, 4, 5], Minute(8), Minute(16))),
            Rule(2, FacultyB, new RuleParameters.AllowedWindow([1, 2, 3, 4, 5], Minute(10), Minute(20))),
        ]);

        combined.Hard.AllowedWindows.Should().HaveCount(5);
        combined.Hard.AllowedWindows.Should().OnlyContain(w => w.FromMinute == Minute(10) && w.ToMinute == Minute(16));
    }

    [Fact]
    public void SRS_RUL_05_disjoint_allowed_windows_leave_an_empty_interval()
    {
        var combined = RuleCombiner.Combine([
            Rule(1, FacultyA, new RuleParameters.AllowedWindow([2], Minute(8), Minute(10))),
            Rule(2, FacultyB, new RuleParameters.AllowedWindow([2], Minute(12), Minute(14))),
        ]);

        combined.Hard.AllowedWindows.Should().ContainSingle().Which.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void SRS_RUL_05_not_before_takes_the_latest_hour()
    {
        var combined = RuleCombiner.Combine([
            Rule(1, FacultyA, new RuleParameters.NotBefore(Minute(9))),
            Rule(2, FacultyB, new RuleParameters.NotBefore(Minute(10, 30))),
        ]);

        combined.Hard.NotBefore!.Value.Should().Be(Minute(10, 30));
    }

    [Fact]
    public void SRS_RUL_05_numeric_limits_take_the_minimum()
    {
        var combined = RuleCombiner.Combine([
            Rule(1, FacultyA, new RuleParameters.MaxDays(4)),
            Rule(2, FacultyB, new RuleParameters.MaxDays(3)),
            Rule(3, FacultyA, new RuleParameters.NoGapsOver(120)),
            Rule(4, FacultyB, new RuleParameters.NoGapsOver(60)),
        ]);

        combined.Hard.MaxDays!.Value.Should().Be(3);
        combined.Hard.NoGapsOver!.Value.Should().Be(60);
    }

    [Fact]
    public void SRS_RUL_05_overlapping_blocked_windows_merge_and_stay_sorted()
    {
        var combined = RuleCombiner.Combine([
            Rule(1, FacultyA, new RuleParameters.BlockedWindow(4, Minute(8), Minute(12))),
            Rule(2, FacultyB, new RuleParameters.BlockedWindow(4, Minute(11), Minute(14))),
            Rule(3, FacultyB, new RuleParameters.BlockedWindow(2, Minute(9), Minute(10))),
        ]);

        combined.Hard.BlockedWindows.Select(w => (w.Day, w.FromMinute, w.ToMinute)).Should()
            .Equal((2, Minute(9), Minute(10)), (4, Minute(8), Minute(14)));
        combined.Hard.BlockedWindows[1].RuleIds.Should().Equal(Id(1), Id(2));
    }

    [Fact]
    public void SRS_RUL_05_a_blocked_window_without_a_day_blocks_every_day()
    {
        var combined = RuleCombiner.Combine([Rule(1, FacultyA, new RuleParameters.BlockedWindow(null, Minute(12), Minute(13)))]);

        combined.Hard.BlockedWindows.Should().HaveCount(7);
    }

    [Fact]
    public void SRS_RUL_05_hard_and_soft_rules_are_combined_apart()
    {
        var combined = RuleCombiner.Combine([
            Rule(1, FacultyA, new RuleParameters.MaxHoursPerDay(6)),
            Rule(2, FacultyB, new RuleParameters.MaxHoursPerDay(4), RuleStrength.Soft),
        ]);

        combined.Hard.MaxHoursPerDay!.Value.Should().Be(6);
        combined.Soft.MaxHoursPerDay!.Value.Should().Be(4);
    }

    [Fact]
    public void SRS_RUL_05_empty_input_gives_neutral_constraints()
    {
        var combined = RuleCombiner.Combine([]);

        combined.Hard.Should().Be(ConstraintSet.Empty);
        combined.Soft.Should().Be(ConstraintSet.Empty);
    }

    [Fact]
    public void SRS_RUL_05_the_order_of_the_rules_does_not_change_the_result()
    {
        RuleInput[] rules =
        [
            Rule(1, FacultyA, new RuleParameters.MaxHoursPerDay(6)),
            Rule(2, FacultyB, new RuleParameters.MaxHoursPerDay(5)),
            Rule(3, FacultyA, new RuleParameters.DayOff(5)),
        ];

        RuleCombiner.Combine(rules).Should().Be(RuleCombiner.Combine([.. rules.Reverse()]));
    }

    [Fact]
    public void SRS_RUL_05_rules_without_a_combination_rule_are_ignored()
    {
        RuleCombiner.Combine([Rule(1, FacultyA, new RuleParameters.Other("room_pin"))]).Hard.Should().Be(ConstraintSet.Empty);
    }

    [Fact]
    public void SRS_RUL_05_a_null_list_is_refused()
    {
        var act = () => RuleCombiner.Combine(null!);

        act.Should().Throw<ArgumentNullException>();
    }
}
