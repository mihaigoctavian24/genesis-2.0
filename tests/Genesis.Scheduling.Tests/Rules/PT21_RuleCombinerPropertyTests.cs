using Genesis.Scheduling.Rules;
using Genesis.Scheduling.Tests.Generators;
using Genesis.Scheduling.Tests.Infrastructure;

namespace Genesis.Scheduling.Tests.Rules;

public sealed class PT21_RuleCombinerPropertyTests
{
    [GenesisProperty]
    public bool PT_21_combination_is_order_independent(RuleSet set) =>
        RuleCombiner.Combine(set.Rules) == RuleCombiner.Combine(set.Shuffled())
        && RuleContradictionDetector.Detect(set.Rules).SequenceEqual(RuleContradictionDetector.Detect(set.Shuffled()));

    [GenesisProperty]
    public bool PT_22_combination_is_idempotent(RuleSet set) =>
        RuleCombiner.Combine([.. set.Rules, .. set.Rules]) == RuleCombiner.Combine(set.Rules);

    [GenesisProperty]
    public bool PT_23_combination_is_at_least_as_restrictive_as_each_rule(RuleSet set)
    {
        var all = RuleCombiner.Combine(set.Rules);
        return set.Rules.All(rule =>
        {
            var alone = RuleCombiner.Combine([rule]);
            return AtLeastAsRestrictive(all.Hard, alone.Hard) && AtLeastAsRestrictive(all.Soft, alone.Soft);
        });
    }

    private static bool AtLeastAsRestrictive(ConstraintSet combined, ConstraintSet single) =>
        Capped(combined.MaxHoursPerDay, single.MaxHoursPerDay)
        && Capped(combined.MaxDays, single.MaxDays)
        && Capped(combined.NoGapsOver, single.NoGapsOver)
        && (single.NotBefore is null || (combined.NotBefore is not null && combined.NotBefore.Value >= single.NotBefore.Value))
        && single.DaysOff.All(d => combined.DaysOff.Any(c => c.Day == d.Day))
        && single.FixedDays.All(d => combined.FixedDays.Any(c => c.Day == d.Day))
        && single.BlockedWindows.All(b => combined.BlockedWindows.Any(c => c.Day == b.Day && c.FromMinute <= b.FromMinute && c.ToMinute >= b.ToMinute))
        && single.AllowedWindows.All(a => combined.AllowedWindows.Any(c =>
            c.Day == a.Day && (c.IsEmpty || (!a.IsEmpty && c.FromMinute >= a.FromMinute && c.ToMinute <= a.ToMinute))));

    private static bool Capped(CombinedLimit? combined, CombinedLimit? single) =>
        single is null || (combined is not null && combined.Value <= single.Value);
}
