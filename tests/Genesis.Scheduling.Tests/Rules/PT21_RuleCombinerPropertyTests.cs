using Genesis.Scheduling.Rules;
using Genesis.Scheduling.Tests.Generators;
using Genesis.Scheduling.Tests.Infrastructure;

namespace Genesis.Scheduling.Tests.Rules;

/// <summary>
/// Properties of the combination and of the contradiction detector (BR-24, BR-25). The combination is checked in both directions:
/// at least as restrictive as each rule (PT-23) and exactly the minimum, union or intersection of the rules (PT-24), so a combiner
/// that over-restricts fails too. The detector is checked against the combination (PT-26) and through the hierarchy (PT-27).
/// </summary>
public sealed class PT21_RuleCombinerPropertyTests
{
    private const int FirstDay = 1;
    private const int LastDay = 7;

    [GenesisProperty]
    public bool PT_21_combination_is_order_independent(RuleSet set) =>
        set.ByTarget().All(rules => RuleCombiner.Combine(rules) == RuleCombiner.Combine([.. rules.Reverse()]))
        && RuleContradictionDetector.Detect(set.Rules).SequenceEqual(RuleContradictionDetector.Detect(set.Shuffled()))
        && RuleContradictionDetector.Detect(set.Rules, ChildOfFirst).SequenceEqual(RuleContradictionDetector.Detect(set.Shuffled(), ChildOfFirst));

    [GenesisProperty]
    public bool PT_22_combination_is_idempotent(RuleSet set) =>
        set.ByTarget().All(rules => RuleCombiner.Combine([.. rules, .. rules]) == RuleCombiner.Combine(rules));

    [GenesisProperty]
    public bool PT_23_combination_is_at_least_as_restrictive_as_each_rule(RuleSet set) =>
        set.ByTarget().All(rules =>
        {
            var all = RuleCombiner.Combine(rules);
            return rules.All(rule =>
            {
                var alone = RuleCombiner.Combine([rule]);
                return AtLeastAsRestrictive(all.Hard, alone.Hard) && AtLeastAsRestrictive(all.Soft, alone.Soft);
            });
        });

    [GenesisProperty]
    public bool PT_24_combination_is_exactly_the_minimum_union_or_intersection_of_the_rules(RuleSet set) =>
        set.ByTarget().All(rules =>
        {
            var combined = RuleCombiner.Combine(rules);
            return Exact(combined.Hard, [.. rules.Where(r => r.Strength == RuleStrength.Hard)])
                && Exact(combined.Soft, [.. rules.Where(r => r.Strength == RuleStrength.Soft)]);
        });

    [GenesisProperty]
    public bool PT_25_no_day_is_constrained_without_a_rule_that_names_it(RuleSet set) =>
        set.ByTarget().All(rules =>
        {
            var hard = RuleCombiner.Combine(rules).Hard;
            var named = rules.Where(r => r.Strength == RuleStrength.Hard).SelectMany(r => r.Parameters switch
            {
                RuleParameters.DayOff d => [d.Day],
                RuleParameters.FreeDay d => [d.Day],
                RuleParameters.FixedDays f => f.Days,
                _ => [],
            }).ToHashSet();
            return hard.DaysOff.All(d => named.Contains(d.Day)) && hard.FixedDays.All(d => named.Contains(d.Day));
        });

    [GenesisProperty]
    public bool PT_26_the_detector_reports_exactly_what_the_combination_makes_impossible(RuleSet set) =>
        set.ByTarget().All(rules =>
        {
            var hard = RuleCombiner.Combine(rules).Hard;
            var found = RuleContradictionDetector.Detect(rules);
            var offDays = hard.DaysOff.Select(d => d.Day).ToHashSet();
            var ids = rules.Select(r => r.RuleId).ToHashSet();
            var owners = rules.ToDictionary(r => r.RuleId, r => r.OwnerFacultyId);

            return Has(found, RuleContradictionKinds.DisjointAllowedWindows) == hard.AllowedWindows.Any(w => w.IsEmpty)
                && Has(found, RuleContradictionKinds.DisjointFixedDays) == (hard.FixedDayRuleIds.Length > 0 && hard.FixedDays.IsEmpty)
                && Has(found, RuleContradictionKinds.FixedDayVsDayOff) == (!hard.FixedDays.IsEmpty && hard.FixedDays.All(d => offDays.Contains(d.Day)))
                && Has(found, RuleContradictionKinds.AllowedWindowBlocked) == AnAllowedWindowSetForItsDayIsBlocked(rules, hard)
                && found.All(c => c.RuleIds.Length > 0 && c.RuleIds.All(ids.Contains)
                    && c.OwnerFacultyIds.SequenceEqual(c.RuleIds.Select(id => owners[id]).Distinct().Order()));
        });

    [GenesisProperty]
    public bool PT_27_a_child_target_is_checked_with_the_rules_of_its_ancestors(RuleSet set)
    {
        // Every rule is on the parent (first target) or the child (second target): the child sees all of them, the parent its own.
        var parent = set.Rules.Where(r => r.TargetId == RuleGenerators.Targets[0]).ToList();
        var asOne = set.Rules.Select(r => r with { TargetId = RuleGenerators.Targets[1] }).ToList();
        var expected = RuleContradictionDetector.Detect(asOne).Concat(RuleContradictionDetector.Detect(parent)).Distinct().ToHashSet();
        var actual = RuleContradictionDetector.Detect(set.Rules, ChildOfFirst);
        var childHasRules = set.Rules.Any(r => r.TargetId == RuleGenerators.Targets[1]);

        return childHasRules
            ? actual.ToHashSet().SetEquals(expected) && actual.Count == actual.Distinct().Count()
            : actual.SequenceEqual(RuleContradictionDetector.Detect(set.Rules));
    }

    private static IReadOnlyDictionary<RuleTarget, IReadOnlyList<RuleTarget>> ChildOfFirst { get; } =
        new Dictionary<RuleTarget, IReadOnlyList<RuleTarget>>
        {
            [new RuleTarget("teacher", RuleGenerators.Targets[1])] = [new RuleTarget("teacher", RuleGenerators.Targets[0])],
        };

    private static bool Has(IReadOnlyList<RuleContradiction> found, string kind) => found.Any(c => c.Kind == kind);

    private static bool AtLeastAsRestrictive(ConstraintSet combined, ConstraintSet single) =>
        Capped(combined.MaxHoursPerDay, single.MaxHoursPerDay)
        && Capped(combined.MaxDays, single.MaxDays)
        && Capped(combined.NoGapsOver, single.NoGapsOver)
        && (single.NotBefore is null || (combined.NotBefore is not null && combined.NotBefore.Value >= single.NotBefore.Value))
        && single.DaysOff.All(d => combined.DaysOff.Any(c => c.Day == d.Day))
        && (single.FixedDayRuleIds.IsEmpty
            || (!combined.FixedDayRuleIds.IsEmpty && combined.FixedDays.All(c => single.FixedDays.Any(d => d.Day == c.Day))))
        && single.BlockedWindows.All(b => combined.BlockedWindows.Any(c => c.Day == b.Day && c.FromMinute <= b.FromMinute && c.ToMinute >= b.ToMinute))
        && single.AllowedWindows.All(a => combined.AllowedWindows.Any(c =>
            c.Day == a.Day && (c.IsEmpty || (!a.IsEmpty && c.FromMinute >= a.FromMinute && c.ToMinute <= a.ToMinute))));

    private static bool Capped(CombinedLimit? combined, CombinedLimit? single) =>
        single is null || (combined is not null && combined.Value <= single.Value);

    private static bool Exact(ConstraintSet set, List<RuleInput> rules) =>
        ExactLimit(set.MaxHoursPerDay, rules, p => p is RuleParameters.MaxHoursPerDay m ? m.Hours : null, min: true)
        && ExactLimit(set.MaxDays, rules, p => p is RuleParameters.MaxDays m ? m.Days : null, min: true)
        && ExactLimit(set.NoGapsOver, rules, p => p is RuleParameters.NoGapsOver m ? m.Minutes : null, min: true)
        && ExactLimit(set.NotBefore, rules, p => p is RuleParameters.NotBefore m ? m.Minute : null, min: false)
        && ExactDaysOff(set, rules)
        && ExactFixedDays(set, rules)
        && ExactAllowed(set, rules)
        && ExactBlocked(set, rules);

    private static bool ExactLimit(CombinedLimit? limit, List<RuleInput> rules, Func<RuleParameters, int?> read, bool min)
    {
        var contributing = rules.Where(r => read(r.Parameters) is not null).ToList();
        if (contributing.Count == 0)
        {
            return limit is null;
        }

        var values = contributing.Select(r => read(r.Parameters)!.Value).ToList();
        return limit is not null
            && limit.Value == (min ? values.Min() : values.Max())
            && limit.RuleIds.SequenceEqual(SortedIds(contributing));
    }

    private static bool ExactDaysOff(ConstraintSet set, List<RuleInput> rules)
    {
        var expected = Enumerable.Range(FirstDay, LastDay)
            .Select(day => (Day: day, Rules: rules.Where(r => (r.Parameters is RuleParameters.DayOff d && d.Day == day)
                || (r.Parameters is RuleParameters.FreeDay f && f.Day == day)).ToList()))
            .Where(e => e.Rules.Count > 0)
            .ToList();
        return set.DaysOff.Length == expected.Count
            && set.DaysOff.Zip(expected).All(p => p.First.Day == p.Second.Day && p.First.RuleIds.SequenceEqual(SortedIds(p.Second.Rules)));
    }

    private static bool ExactFixedDays(ConstraintSet set, List<RuleInput> rules)
    {
        var fixedRules = rules.Where(r => r.Parameters is RuleParameters.FixedDays { Days.Count: > 0 }).ToList();
        if (fixedRules.Count == 0)
        {
            return set.FixedDays.IsEmpty && set.FixedDayRuleIds.IsEmpty;
        }

        var ids = SortedIds(fixedRules);
        var days = Enumerable.Range(FirstDay, LastDay)
            .Where(day => fixedRules.All(r => ((RuleParameters.FixedDays)r.Parameters).Days.Contains(day)))
            .ToList();
        return set.FixedDayRuleIds.SequenceEqual(ids)
            && set.FixedDays.Select(d => d.Day).SequenceEqual(days)
            && set.FixedDays.All(d => d.RuleIds.SequenceEqual(ids));
    }

    private static bool ExactAllowed(ConstraintSet set, List<RuleInput> rules)
    {
        var expected = new List<(int Day, int From, int To, Guid[] Ids)>();
        for (var day = FirstDay; day <= LastDay; day++)
        {
            var onDay = rules
                .Where(r => r.Parameters is RuleParameters.AllowedWindow w && (w.Days.Count == 0 || w.Days.Contains(day)))
                .ToList();
            if (onDay.Count == 0)
            {
                continue;
            }

            var from = onDay.Max(r => ((RuleParameters.AllowedWindow)r.Parameters).FromMinute);
            var to = onDay.Min(r => ((RuleParameters.AllowedWindow)r.Parameters).ToMinute);
            expected.Add(to > from ? (day, from, to, [.. SortedIds(onDay)]) : (day, 0, 0, [.. SortedIds(onDay)]));
        }

        return set.AllowedWindows.Length == expected.Count
            && set.AllowedWindows.Zip(expected).All(p => p.First.Day == p.Second.Day && p.First.FromMinute == p.Second.From
                && p.First.ToMinute == p.Second.To && p.First.RuleIds.SequenceEqual(p.Second.Ids));
    }

    private static bool ExactBlocked(ConstraintSet set, List<RuleInput> rules)
    {
        for (var day = FirstDay; day <= LastDay; day++)
        {
            var onDay = rules
                .Where(r => r.Parameters is RuleParameters.BlockedWindow w && w.ToMinute > w.FromMinute && (w.Day is null || w.Day == day))
                .ToList();
            var merged = set.BlockedWindows.Where(b => b.Day == day).ToList();
            var expectedMinutes = onDay
                .SelectMany(r => (RuleParameters.BlockedWindow)r.Parameters is var w ? Enumerable.Range(w.FromMinute, w.ToMinute - w.FromMinute) : [])
                .ToHashSet();
            var actualMinutes = merged.SelectMany(b => Enumerable.Range(b.FromMinute, b.ToMinute - b.FromMinute)).ToHashSet();
            var separated = merged.Zip(merged.Skip(1)).All(p => p.First.ToMinute < p.Second.FromMinute);
            var ids = merged.SelectMany(b => b.RuleIds).Distinct().Order();
            if (!expectedMinutes.SetEquals(actualMinutes) || !separated || !ids.SequenceEqual(SortedIds(onDay)))
            {
                return false;
            }
        }

        return set.BlockedWindows.All(b => b.Day is >= FirstDay and <= LastDay);
    }

    // The definition of allowed_window_blocked: a day whose combined allowed window is not empty, that a window rule names
    // explicitly, and that the hard blocked windows cover minute by minute.
    private static bool AnAllowedWindowSetForItsDayIsBlocked(IReadOnlyList<RuleInput> rules, ConstraintSet hard) =>
        hard.AllowedWindows.Any(window =>
            !window.IsEmpty
            && rules.Any(r => r.Strength == RuleStrength.Hard && r.Parameters is RuleParameters.AllowedWindow w && w.Days.Contains(window.Day))
            && Enumerable.Range(window.FromMinute, window.ToMinute - window.FromMinute)
                .All(minute => hard.BlockedWindows.Any(b => b.Day == window.Day && b.FromMinute <= minute && minute < b.ToMinute)));

    private static IEnumerable<Guid> SortedIds(IEnumerable<RuleInput> rules) => rules.Select(r => r.RuleId).Distinct().Order();
}
