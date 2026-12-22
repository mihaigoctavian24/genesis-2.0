using System.Collections.Immutable;

namespace Genesis.Scheduling.Rules;

/// <summary>
/// Combines the active rules of one effective target across faculties (BR-24, D-32): the most restrictive value wins, so the
/// result does not depend on which faculty wrote first. Pure and deterministic; the output is sorted.
/// </summary>
public static class RuleCombiner
{
    private const int FirstDay = 1;
    private const int LastDay = 7;

    /// <summary>Combines the rules; hard and soft rules are combined separately.</summary>
    public static CombinedConstraints Combine(IReadOnlyList<RuleInput> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return new CombinedConstraints(
            CombineStrength(rules, RuleStrength.Hard),
            CombineStrength(rules, RuleStrength.Soft));
    }

    private static ConstraintSet CombineStrength(IReadOnlyList<RuleInput> all, RuleStrength strength)
    {
        var rules = all.Where(r => r.Strength == strength).ToList();
        return new ConstraintSet
        {
            MaxHoursPerDay = Limit(rules, p => p is RuleParameters.MaxHoursPerDay m ? m.Hours : null, min: true),
            MaxDays = Limit(rules, p => p is RuleParameters.MaxDays m ? m.Days : null, min: true),
            NoGapsOver = Limit(rules, p => p is RuleParameters.NoGapsOver m ? m.Minutes : null, min: true),
            NotBefore = Limit(rules, p => p is RuleParameters.NotBefore m ? m.Minute : null, min: false),
            DaysOff = Days(rules, p => p switch
            {
                RuleParameters.DayOff d => [d.Day],
                RuleParameters.FreeDay d => [d.Day],
                _ => [],
            }),
            FixedDays = AllowedDays(rules, out var fixedRuleIds),
            FixedDayRuleIds = fixedRuleIds,
            BlockedWindows = Blocked(rules),
            AllowedWindows = Allowed(rules),
        };
    }

    private static CombinedLimit? Limit(List<RuleInput> rules, Func<RuleParameters, int?> read, bool min)
    {
        int? value = null;
        var ids = new List<Guid>();
        foreach (var rule in rules)
        {
            if (read(rule.Parameters) is not { } v)
            {
                continue;
            }

            ids.Add(rule.RuleId);
            value = value is null ? v : (min ? Math.Min(value.Value, v) : Math.Max(value.Value, v));
        }

        return value is null ? null : new CombinedLimit(value.Value, Sorted(ids));
    }

    private static ImmutableArray<CombinedDay> Days(List<RuleInput> rules, Func<RuleParameters, IReadOnlyList<int>> read)
    {
        var byDay = new SortedDictionary<int, List<Guid>>();
        foreach (var rule in rules)
        {
            foreach (var day in read(rule.Parameters))
            {
                if (!byDay.TryGetValue(day, out var ids))
                {
                    byDay[day] = ids = [];
                }

                ids.Add(rule.RuleId);
            }
        }

        return [.. byDay.Select(e => new CombinedDay(e.Key, Sorted(e.Value)))];
    }

    // fixed_day means "only on these days" (docs/03 §7, P10 domain D_s): the sets intersect, so the strictest faculty wins. A rule
    // with an empty list allows every day (the impact estimate reads it the same way) and does not take part.
    private static ImmutableArray<CombinedDay> AllowedDays(List<RuleInput> rules, out ImmutableArray<Guid> ruleIds)
    {
        var fixedRules = rules
            .Select(r => (r.RuleId, Days: r.Parameters is RuleParameters.FixedDays { Days.Count: > 0 } f ? f.Days : null))
            .Where(r => r.Days is not null)
            .ToList();
        ruleIds = Sorted([.. fixedRules.Select(r => r.RuleId)]);
        if (fixedRules.Count == 0)
        {
            return [];
        }

        var ids = ruleIds;
        return
        [
            .. Enumerable.Range(FirstDay, LastDay)
                .Where(day => fixedRules.TrueForAll(r => r.Days!.Contains(day)))
                .Select(day => new CombinedDay(day, ids)),
        ];
    }

    private static ImmutableArray<CombinedInterval> Blocked(List<RuleInput> rules)
    {
        var intervals = new List<(int Day, int From, int To, Guid Id)>();
        foreach (var rule in rules)
        {
            if (rule.Parameters is not RuleParameters.BlockedWindow w || w.ToMinute <= w.FromMinute)
            {
                continue;
            }

            foreach (var day in w.Day is { } d ? [d] : Enumerable.Range(FirstDay, LastDay))
            {
                intervals.Add((day, w.FromMinute, w.ToMinute, rule.RuleId));
            }
        }

        var merged = new List<(int Day, int From, int To, List<Guid> Ids)>();
        foreach (var (day, from, to, id) in intervals.OrderBy(i => i.Day).ThenBy(i => i.From).ThenBy(i => i.To))
        {
            if (merged.Count > 0 && merged[^1].Day == day && from <= merged[^1].To)
            {
                var last = merged[^1];
                last.Ids.Add(id);
                merged[^1] = (day, last.From, Math.Max(last.To, to), last.Ids);
            }
            else
            {
                merged.Add((day, from, to, [id]));
            }
        }

        return [.. merged.Select(m => new CombinedInterval(m.Day, m.From, m.To, Sorted(m.Ids)))];
    }

    private static ImmutableArray<CombinedInterval> Allowed(List<RuleInput> rules)
    {
        var byDay = new SortedDictionary<int, (int From, int To, List<Guid> Ids)>();
        foreach (var rule in rules)
        {
            if (rule.Parameters is not RuleParameters.AllowedWindow w)
            {
                continue;
            }

            foreach (var day in w.Days.Count == 0 ? Enumerable.Range(FirstDay, LastDay) : w.Days)
            {
                if (byDay.TryGetValue(day, out var current))
                {
                    current.Ids.Add(rule.RuleId);
                    byDay[day] = (Math.Max(current.From, w.FromMinute), Math.Min(current.To, w.ToMinute), current.Ids);
                }
                else
                {
                    byDay[day] = (w.FromMinute, w.ToMinute, [rule.RuleId]);
                }
            }
        }

        return
        [
            .. byDay.Select(e => e.Value.To > e.Value.From
                ? new CombinedInterval(e.Key, e.Value.From, e.Value.To, Sorted(e.Value.Ids))
                : new CombinedInterval(e.Key, 0, 0, Sorted(e.Value.Ids))),
        ];
    }

    private static ImmutableArray<Guid> Sorted(List<Guid> ids)
    {
        var distinct = ids.Distinct().ToList();
        distinct.Sort();
        return [.. distinct];
    }
}
