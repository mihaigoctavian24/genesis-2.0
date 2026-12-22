using Genesis.Scheduling.Rules;
using static Genesis.Scheduling.Tests.Rules.RuleTestSupport;

namespace Genesis.Scheduling.Tests.Rules;

public sealed class RuleContradictionDetectorTests
{
    [Fact]
    public void SRS_RUL_06_fixed_day_monday_against_day_off_monday_names_both_rules_and_faculties()
    {
        var found = RuleContradictionDetector.Detect([
            Rule(1, FacultyA, new RuleParameters.FixedDays([1])),
            Rule(2, FacultyB, new RuleParameters.DayOff(1)),
        ]);

        found.Should().ContainSingle().Which.Should().Be(new RuleContradiction(
            RuleContradictionKinds.FixedDayVsDayOff,
            [Id(1), Id(2)],
            [FacultyA, FacultyB]));
    }

    [Fact]
    public void SRS_RUL_06_fixed_day_against_free_day_is_a_contradiction_too()
    {
        RuleContradictionDetector.Detect([
            Rule(1, FacultyA, new RuleParameters.FixedDays([2, 4]), kind: "group"),
            Rule(2, FacultyA, new RuleParameters.FreeDay(4), kind: "group"),
        ]).Should().ContainSingle().Which.OwnerFacultyIds.Should().Equal(FacultyA);
    }

    [Fact]
    public void SRS_RUL_06_fixed_day_and_day_off_on_different_days_do_not_contradict()
    {
        RuleContradictionDetector.Detect([
            Rule(1, FacultyA, new RuleParameters.FixedDays([1])),
            Rule(2, FacultyB, new RuleParameters.DayOff(5)),
        ]).Should().BeEmpty();
    }

    [Fact]
    public void SRS_RUL_06_disjoint_allowed_windows_are_a_contradiction()
    {
        var found = RuleContradictionDetector.Detect([
            Rule(1, FacultyA, new RuleParameters.AllowedWindow([], Minute(8), Minute(10))),
            Rule(2, FacultyB, new RuleParameters.AllowedWindow([], Minute(16), Minute(20))),
        ]);

        found.Should().ContainSingle().Which.Kind.Should().Be(RuleContradictionKinds.DisjointAllowedWindows);
        found[0].RuleIds.Should().Equal(Id(1), Id(2));
    }

    [Fact]
    public void SRS_RUL_06_overlapping_allowed_windows_do_not_contradict()
    {
        RuleContradictionDetector.Detect([
            Rule(1, FacultyA, new RuleParameters.AllowedWindow([1], Minute(8), Minute(12))),
            Rule(2, FacultyB, new RuleParameters.AllowedWindow([1], Minute(10), Minute(14))),
        ]).Should().BeEmpty();
    }

    [Fact]
    public void SRS_RUL_06_max_days_2_with_three_fixed_days_is_a_contradiction()
    {
        var found = RuleContradictionDetector.Detect([
            Rule(1, FacultyA, new RuleParameters.MaxDays(2)),
            Rule(2, FacultyB, new RuleParameters.FixedDays([1, 3, 5])),
        ]);

        found.Should().ContainSingle().Which.Kind.Should().Be(RuleContradictionKinds.MaxDaysBelowFixedDays);
        found[0].OwnerFacultyIds.Should().Equal(FacultyA, FacultyB);
    }

    [Fact]
    public void SRS_RUL_06_max_days_equal_to_the_fixed_days_is_fine()
    {
        RuleContradictionDetector.Detect([
            Rule(1, FacultyA, new RuleParameters.MaxDays(3)),
            Rule(2, FacultyB, new RuleParameters.FixedDays([1, 3, 5])),
        ]).Should().BeEmpty();
    }

    [Fact]
    public void SRS_RUL_06_soft_rules_never_contradict()
    {
        RuleContradictionDetector.Detect([
            Rule(1, FacultyA, new RuleParameters.FixedDays([1])),
            Rule(2, FacultyB, new RuleParameters.DayOff(1), RuleStrength.Soft),
        ]).Should().BeEmpty();
    }

    [Fact]
    public void SRS_RUL_06_empty_input_has_no_contradictions()
    {
        RuleContradictionDetector.Detect([]).Should().BeEmpty();
    }

    [Fact]
    public void SRS_RUL_06_the_order_of_the_rules_does_not_change_the_result()
    {
        RuleInput[] rules =
        [
            Rule(1, FacultyA, new RuleParameters.FixedDays([1, 2])),
            Rule(2, FacultyB, new RuleParameters.DayOff(2)),
            Rule(3, FacultyB, new RuleParameters.DayOff(1)),
        ];

        RuleContradictionDetector.Detect(rules).Should().Equal(RuleContradictionDetector.Detect([.. rules.Reverse()]));
        RuleContradictionDetector.Detect(rules).Should().HaveCount(2);
    }

    [Fact]
    public void SRS_RUL_06_rules_of_different_targets_do_not_contradict_each_other()
    {
        var other = new RuleInput(Id(2), FacultyB, "teacher", Guid.Parse("dddddddd-0000-0000-0000-000000000004"), RuleStrength.Hard, new RuleParameters.DayOff(1));

        RuleContradictionDetector.Detect([Rule(1, FacultyA, new RuleParameters.FixedDays([1])), other]).Should().BeEmpty();
    }
}
