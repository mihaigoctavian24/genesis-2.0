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
    public void SRS_RUL_06_fixed_days_with_one_day_left_after_the_days_off_do_not_contradict()
    {
        // fixed_day means "only on these days": Tuesday is still allowed.
        RuleContradictionDetector.Detect([
            Rule(1, FacultyA, new RuleParameters.FixedDays([1, 2])),
            Rule(2, FacultyB, new RuleParameters.DayOff(1)),
        ]).Should().BeEmpty();
    }

    [Fact]
    public void SRS_RUL_06_fixed_days_all_covered_by_days_off_name_the_fixed_and_the_covering_rules()
    {
        var found = RuleContradictionDetector.Detect([
            Rule(1, FacultyA, new RuleParameters.FixedDays([1, 2])),
            Rule(2, FacultyB, new RuleParameters.DayOff(1)),
            Rule(3, FacultyB, new RuleParameters.DayOff(2)),
            Rule(4, FacultyB, new RuleParameters.DayOff(5)),
        ]);

        found.Should().ContainSingle().Which.Should().Be(new RuleContradiction(
            RuleContradictionKinds.FixedDayVsDayOff,
            [Id(1), Id(2), Id(3)],
            [FacultyA, FacultyB]));
    }

    [Fact]
    public void SRS_RUL_06_fixed_day_sets_that_share_no_day_are_a_contradiction()
    {
        var found = RuleContradictionDetector.Detect([
            Rule(1, FacultyA, new RuleParameters.FixedDays([1])),
            Rule(2, FacultyB, new RuleParameters.FixedDays([3])),
        ]);

        found.Should().ContainSingle().Which.Should().Be(new RuleContradiction(
            RuleContradictionKinds.DisjointFixedDays,
            [Id(1), Id(2)],
            [FacultyA, FacultyB]));
    }

    [Fact]
    public void SRS_RUL_06_fixed_day_sets_that_share_a_day_do_not_contradict()
    {
        RuleContradictionDetector.Detect([
            Rule(1, FacultyA, new RuleParameters.FixedDays([1, 3])),
            Rule(2, FacultyB, new RuleParameters.FixedDays([3, 5])),
        ]).Should().BeEmpty();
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
    public void SRS_RUL_06_disjoint_allowed_windows_name_only_the_rules_that_bound_the_empty_interval()
    {
        // IN-C-11: the wide window of faculty C overlaps both others and is not part of the conflict.
        var facultyC = Guid.Parse("cccccccc-0000-0000-0000-00000000000c");
        var found = RuleContradictionDetector.Detect([
            Rule(1, facultyC, new RuleParameters.AllowedWindow([1], Minute(8), Minute(18))),
            Rule(2, FacultyA, new RuleParameters.AllowedWindow([1], Minute(8), Minute(10))),
            Rule(3, FacultyB, new RuleParameters.AllowedWindow([1], Minute(16), Minute(20))),
        ]);

        found.Should().ContainSingle().Which.Should().Be(new RuleContradiction(
            RuleContradictionKinds.DisjointAllowedWindows,
            [Id(2), Id(3)],
            [FacultyA, FacultyB]));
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
    public void SRS_RUL_06_a_day_limit_below_the_number_of_allowed_days_is_not_a_contradiction()
    {
        // With "only on these days", max_days 1 picks one of Monday, Wednesday, Friday.
        RuleContradictionDetector.Detect([
            Rule(1, FacultyA, new RuleParameters.MaxDays(1)),
            Rule(2, FacultyB, new RuleParameters.FixedDays([1, 3, 5])),
        ]).Should().BeEmpty();
    }

    [Fact]
    public void SRS_RUL_06_a_blocked_window_covering_a_window_set_for_that_day_is_a_contradiction()
    {
        var found = RuleContradictionDetector.Detect([
            Rule(1, FacultyA, new RuleParameters.AllowedWindow([1], Minute(8), Minute(10)), kind: "component"),
            Rule(2, FacultyA, new RuleParameters.BlockedWindow(1, Minute(7), Minute(9)), kind: "component"),
            Rule(3, FacultyB, new RuleParameters.BlockedWindow(1, Minute(9), Minute(12)), kind: "component"),
            Rule(4, FacultyB, new RuleParameters.BlockedWindow(1, Minute(14), Minute(15)), kind: "component"),
        ]);

        found.Should().ContainSingle().Which.Should().Be(new RuleContradiction(
            RuleContradictionKinds.AllowedWindowBlocked,
            [Id(1), Id(2), Id(3)],
            [FacultyA, FacultyB]));
    }

    [Fact]
    public void SRS_RUL_06_a_blocked_day_under_an_every_day_window_is_a_free_day_not_a_contradiction()
    {
        RuleContradictionDetector.Detect([
            Rule(1, FacultyA, new RuleParameters.AllowedWindow([], Minute(8), Minute(14)), kind: "component"),
            Rule(2, FacultyA, new RuleParameters.BlockedWindow(3, Minute(8), Minute(14)), kind: "component"),
        ]).Should().BeEmpty();
    }

    [Fact]
    public void SRS_RUL_06_a_blocked_window_that_leaves_a_minute_of_the_window_is_fine()
    {
        RuleContradictionDetector.Detect([
            Rule(1, FacultyA, new RuleParameters.AllowedWindow([1], Minute(8), Minute(10)), kind: "component"),
            Rule(2, FacultyA, new RuleParameters.BlockedWindow(1, Minute(8), Minute(9, 55)), kind: "component"),
        ]).Should().BeEmpty();
    }

    [Fact]
    public void SRS_RUL_06_a_faculty_window_and_a_disjoint_section_window_contradict_through_the_hierarchy()
    {
        var section = new RuleTarget("section", Guid.Parse("50000000-0000-0000-0000-000000000001"));
        var component = new RuleTarget("component", Guid.Parse("c0000000-0000-0000-0000-000000000001"));
        var program = new RuleTarget("program", Guid.Parse("90000000-0000-0000-0000-000000000001"));
        var faculty = new RuleTarget("faculty", FacultyA);
        RuleInput[] rules =
        [
            On(1, FacultyA, faculty, new RuleParameters.AllowedWindow([], Minute(8), Minute(12))),
            On(2, FacultyA, section, new RuleParameters.AllowedWindow([], Minute(14), Minute(16))),
        ];
        var ancestors = new Dictionary<RuleTarget, IReadOnlyList<RuleTarget>> { [section] = [component, program, faculty] };

        RuleContradictionDetector.Detect(rules).Should().BeEmpty();
        RuleContradictionDetector.Detect(rules, ancestors).Should().ContainSingle().Which.Should().Be(new RuleContradiction(
            RuleContradictionKinds.DisjointAllowedWindows,
            [Id(1), Id(2)],
            [FacultyA]));
    }

    [Fact]
    public void SRS_RUL_06_component_and_section_fixed_days_intersect_through_the_hierarchy()
    {
        var section = new RuleTarget("section", Guid.Parse("50000000-0000-0000-0000-000000000001"));
        var component = new RuleTarget("component", Guid.Parse("c0000000-0000-0000-0000-000000000001"));
        var sibling = new RuleTarget("section", Guid.Parse("50000000-0000-0000-0000-000000000002"));
        RuleInput[] rules =
        [
            On(1, FacultyA, component, new RuleParameters.FixedDays([2, 4])),
            On(2, FacultyB, section, new RuleParameters.FixedDays([3])),
            On(3, FacultyB, sibling, new RuleParameters.FixedDays([1])),
        ];
        var ancestors = new Dictionary<RuleTarget, IReadOnlyList<RuleTarget>> { [section] = [component], [sibling] = [component] };

        // The two sections never meet each other: only each with its component.
        RuleContradictionDetector.Detect(rules, ancestors).Should().Equal(
            new RuleContradiction(RuleContradictionKinds.DisjointFixedDays, [Id(1), Id(2)], [FacultyA, FacultyB]),
            new RuleContradiction(RuleContradictionKinds.DisjointFixedDays, [Id(1), Id(3)], [FacultyA, FacultyB]));
    }

    [Fact]
    public void SRS_RUL_06_a_contradiction_among_ancestors_is_reported_once()
    {
        var section = new RuleTarget("section", Guid.Parse("50000000-0000-0000-0000-000000000001"));
        var program = new RuleTarget("program", Guid.Parse("90000000-0000-0000-0000-000000000001"));
        var faculty = new RuleTarget("faculty", FacultyA);
        RuleInput[] rules =
        [
            On(1, FacultyA, faculty, new RuleParameters.AllowedWindow([], Minute(8), Minute(10))),
            On(2, FacultyA, program, new RuleParameters.AllowedWindow([], Minute(12), Minute(14))),
            On(3, FacultyA, section, new RuleParameters.NotBefore(Minute(8))),
        ];
        var ancestors = new Dictionary<RuleTarget, IReadOnlyList<RuleTarget>> { [section] = [program, faculty], [program] = [faculty] };

        RuleContradictionDetector.Detect(rules, ancestors).Should().ContainSingle()
            .Which.RuleIds.Should().Equal(Id(1), Id(2));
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
            Rule(4, FacultyA, new RuleParameters.FixedDays([4])),
        ];

        RuleContradictionDetector.Detect(rules).Should().Equal(RuleContradictionDetector.Detect([.. rules.Reverse()]));
        RuleContradictionDetector.Detect(rules).Should().ContainSingle().Which.Kind.Should().Be(RuleContradictionKinds.DisjointFixedDays);
    }

    [Fact]
    public void SRS_RUL_06_rules_of_different_targets_do_not_contradict_each_other()
    {
        var other = new RuleInput(Id(2), FacultyB, "teacher", Guid.Parse("dddddddd-0000-0000-0000-000000000004"), RuleStrength.Hard, new RuleParameters.DayOff(1));

        RuleContradictionDetector.Detect([Rule(1, FacultyA, new RuleParameters.FixedDays([1])), other]).Should().BeEmpty();
    }

    private static RuleInput On(int n, Guid faculty, RuleTarget target, RuleParameters parameters) =>
        new(Id(n), faculty, target.Kind, target.Id, RuleStrength.Hard, parameters);
}
