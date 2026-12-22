using System.Collections.Immutable;

namespace Genesis.Scheduling.Rules;

/// <summary>
/// Finds hard contradictions among the rules of one effective target (BR-25, D-33): rules that cannot all hold at once.
/// Soft rules never contradict. Pure; the output is sorted and independent of the input order.
/// </summary>
/// <remarks>
/// <para>The detector reads the rules the way <see cref="RuleCombiner"/> combines them, so a contradiction is exactly a combined
/// hard constraint that leaves nothing:</para>
/// <list type="bullet">
/// <item><see cref="RuleContradictionKinds.DisjointFixedDays"/>: the fixed-day sets ("only on these days") share no day;</item>
/// <item><see cref="RuleContradictionKinds.FixedDayVsDayOff"/>: every day they share is a day off or a free day;</item>
/// <item><see cref="RuleContradictionKinds.DisjointAllowedWindows"/>: the allowed windows of a day share no minute; only the rules
/// that bound the empty interval (latest start, earliest end) are named;</item>
/// <item><see cref="RuleContradictionKinds.AllowedWindowBlocked"/>: hard blocked windows cover the whole allowed window of a day that
/// a time window names explicitly. A window that holds every day and is blocked on one day is a free day, not a contradiction.</item>
/// </list>
/// <para>A day limit (<c>max_days</c>) never contradicts the fixed days: the target can be held on fewer of the allowed days.</para>
/// <para>With <c>ancestors</c>, the rules of a target are checked together with those of its ancestors in the hierarchy (a section
/// with its component, the programme and the faculty; a group with its parent groups, the programme and the faculty), the rules
/// that bind it. Siblings are never checked against each other.</para>
/// </remarks>
public static class RuleContradictionDetector
{
    private static readonly IReadOnlyDictionary<RuleTarget, IReadOnlyList<RuleTarget>> NoAncestors =
        new Dictionary<RuleTarget, IReadOnlyList<RuleTarget>>();

    /// <summary>Detects the contradictions among the hard rules of each target, without the hierarchy.</summary>
    public static IReadOnlyList<RuleContradiction> Detect(IReadOnlyList<RuleInput> rules) => Detect(rules, NoAncestors);

    /// <summary>
    /// Detects the contradictions among the hard rules of each target that holds a rule, together with the hard rules of its
    /// <paramref name="ancestors"/> (a target missing from the map has none). A contradiction found on several targets is reported once.
    /// </summary>
    public static IReadOnlyList<RuleContradiction> Detect(IReadOnlyList<RuleInput> rules, IReadOnlyDictionary<RuleTarget, IReadOnlyList<RuleTarget>> ancestors)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(ancestors);

        var byTarget = rules
            .Where(r => r.Strength == RuleStrength.Hard)
            .GroupBy(r => new RuleTarget(r.TargetKind, r.TargetId))
            .ToDictionary(g => g.Key, g => g.ToList());

        var found = new List<RuleContradiction>();
        foreach (var (target, own) in byTarget)
        {
            var effective = new List<RuleInput>(own);
            foreach (var ancestor in ancestors.GetValueOrDefault(target) ?? [])
            {
                if (ancestor != target && byTarget.TryGetValue(ancestor, out var inherited))
                {
                    effective.AddRange(inherited);
                }
            }

            effective = [.. effective.DistinctBy(r => r.RuleId)];
            var combined = RuleCombiner.Combine(effective).Hard;
            FixedDays(effective, combined, found);
            DisjointWindows(effective, combined, found);
            BlockedWindows(effective, combined, found);
        }

        found.Sort(Compare);
        return found.Distinct().ToList();
    }

    private static void FixedDays(List<RuleInput> rules, ConstraintSet combined, List<RuleContradiction> found)
    {
        if (combined.FixedDayRuleIds.IsEmpty)
        {
            return;
        }

        var fixedRules = rules.Where(r => combined.FixedDayRuleIds.Contains(r.RuleId)).ToList();
        if (combined.FixedDays.IsEmpty)
        {
            found.Add(Make(RuleContradictionKinds.DisjointFixedDays, fixedRules));
            return;
        }

        var allowed = combined.FixedDays.Select(d => d.Day).ToHashSet();
        var off = combined.DaysOff.Where(d => allowed.Contains(d.Day)).ToList();
        if (off.Count == allowed.Count)
        {
            var offIds = off.SelectMany(d => d.RuleIds).ToHashSet();
            found.Add(Make(RuleContradictionKinds.FixedDayVsDayOff, [.. fixedRules, .. rules.Where(r => offIds.Contains(r.RuleId))]));
        }
    }

    private static void DisjointWindows(List<RuleInput> rules, ConstraintSet combined, List<RuleContradiction> found)
    {
        foreach (var window in combined.AllowedWindows.Where(w => w.IsEmpty))
        {
            var onDay = AllowedOn(rules, window.Day);
            var from = onDay.Max(w => w.Window.FromMinute);
            var to = onDay.Min(w => w.Window.ToMinute);

            // The latest start and the earliest end are enough to empty the interval (Helly in one dimension).
            found.Add(Make(
                RuleContradictionKinds.DisjointAllowedWindows,
                onDay.Where(w => w.Window.FromMinute == from || w.Window.ToMinute == to).Select(w => w.Rule)));
        }
    }

    private static void BlockedWindows(List<RuleInput> rules, ConstraintSet combined, List<RuleContradiction> found)
    {
        foreach (var window in combined.AllowedWindows.Where(w => !w.IsEmpty))
        {
            var onDay = AllowedOn(rules, window.Day);
            if (!onDay.Exists(w => w.Window.Days.Contains(window.Day)))
            {
                continue;
            }

            var covering = combined.BlockedWindows.FirstOrDefault(b =>
                b.Day == window.Day && b.FromMinute <= window.FromMinute && b.ToMinute >= window.ToMinute);
            if (covering is null)
            {
                continue;
            }

            var blockers = rules.Where(r => r.Parameters is RuleParameters.BlockedWindow b
                && b.ToMinute > b.FromMinute
                && (b.Day is null || b.Day == window.Day)
                && b.FromMinute < window.ToMinute
                && b.ToMinute > window.FromMinute);
            var bounds = onDay.Where(w => w.Window.FromMinute == window.FromMinute || w.Window.ToMinute == window.ToMinute).Select(w => w.Rule);
            found.Add(Make(RuleContradictionKinds.AllowedWindowBlocked, [.. bounds, .. blockers]));
        }
    }

    private static List<(RuleInput Rule, RuleParameters.AllowedWindow Window)> AllowedOn(List<RuleInput> rules, int day) =>
        [.. rules
            .Select(r => (Rule: r, Window: r.Parameters as RuleParameters.AllowedWindow))
            .Where(p => p.Window is not null && (p.Window.Days.Count == 0 || p.Window.Days.Contains(day)))
            .Select(p => (p.Rule, p.Window!))];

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
