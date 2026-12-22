using System.Collections.Immutable;

namespace Genesis.Scheduling.Rules;

/// <summary>
/// Finds hard contradictions among the rules of one effective target (BR-25, D-33): rules that cannot all hold at once.
/// Soft rules never contradict. Pure; the output is sorted and independent of the input order.
/// </summary>
public static class RuleContradictionDetector
{
    /// <summary>Detects the contradictions among the hard rules.</summary>
    public static IReadOnlyList<RuleContradiction> Detect(IReadOnlyList<RuleInput> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var found = new List<RuleContradiction>();
        foreach (var target in rules.Where(r => r.Strength == RuleStrength.Hard).GroupBy(r => (r.TargetKind, r.TargetId)))
        {
            var hard = target.ToList();
            FixedDayVsDayOff(hard, found);
            DisjointWindows(hard, found);
            MaxDaysBelowFixedDays(hard, found);
        }

        found.Sort(Compare);
        return found.Distinct().ToList();
    }

    private static void FixedDayVsDayOff(List<RuleInput> rules, List<RuleContradiction> found)
    {
        foreach (var fixedRule in rules.Where(r => r.Parameters is RuleParameters.FixedDays))
        {
            var fixedDays = ((RuleParameters.FixedDays)fixedRule.Parameters).Days;
            foreach (var off in rules)
            {
                var day = off.Parameters switch
                {
                    RuleParameters.DayOff d => d.Day,
                    RuleParameters.FreeDay d => d.Day,
                    _ => (int?)null,
                };
                if (day is { } offDay && fixedDays.Contains(offDay))
                {
                    found.Add(Make(RuleContradictionKinds.FixedDayVsDayOff, [fixedRule, off]));
                }
            }
        }
    }

    private static void DisjointWindows(List<RuleInput> rules, List<RuleContradiction> found)
    {
        var allowed = rules.Where(r => r.Parameters is RuleParameters.AllowedWindow).ToList();
        for (var day = 1; day <= 7; day++)
        {
            var onDay = allowed
                .Where(r => ((RuleParameters.AllowedWindow)r.Parameters) is var w && (w.Days.Count == 0 || w.Days.Contains(day)))
                .ToList();
            if (onDay.Count == 0)
            {
                continue;
            }

            var from = onDay.Max(r => ((RuleParameters.AllowedWindow)r.Parameters).FromMinute);
            var to = onDay.Min(r => ((RuleParameters.AllowedWindow)r.Parameters).ToMinute);
            if (to <= from)
            {
                found.Add(Make(RuleContradictionKinds.DisjointAllowedWindows, onDay));
            }
        }
    }

    private static void MaxDaysBelowFixedDays(List<RuleInput> rules, List<RuleContradiction> found)
    {
        var fixedRules = rules.Where(r => r.Parameters is RuleParameters.FixedDays).ToList();
        var fixedCount = fixedRules.SelectMany(r => ((RuleParameters.FixedDays)r.Parameters).Days).Distinct().Count();
        var binding = rules.Where(r => r.Parameters is RuleParameters.MaxDays m && m.Days < fixedCount).ToList();
        if (binding.Count > 0)
        {
            found.Add(Make(RuleContradictionKinds.MaxDaysBelowFixedDays, [.. binding, .. fixedRules]));
        }
    }

    private static RuleContradiction Make(string kind, IEnumerable<RuleInput> involved)
    {
        var list = involved.DistinctBy(r => r.RuleId).ToList();
        var ruleIds = list.Select(r => r.RuleId).ToList();
        ruleIds.Sort();
        var owners = list.Select(r => r.OwnerFacultyId).Distinct().ToList();
        owners.Sort();
        return new RuleContradiction(kind, [.. ruleIds], [.. owners]);
    }

    private static int Compare(RuleContradiction a, RuleContradiction b)
    {
        var byKind = string.CompareOrdinal(a.Kind, b.Kind);
        if (byKind != 0)
        {
            return byKind;
        }

        var shared = Math.Min(a.RuleIds.Length, b.RuleIds.Length);
        for (var i = 0; i < shared; i++)
        {
            var c = a.RuleIds[i].CompareTo(b.RuleIds[i]);
            if (c != 0)
            {
                return c;
            }
        }

        return a.RuleIds.Length.CompareTo(b.RuleIds.Length);
    }
}
