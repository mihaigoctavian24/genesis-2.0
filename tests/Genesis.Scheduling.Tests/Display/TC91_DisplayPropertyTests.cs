using Genesis.Scheduling.Display;
using Genesis.Scheduling.Model;
using Genesis.Scheduling.Tests.Generators;
using Genesis.Scheduling.Tests.Infrastructure;

namespace Genesis.Scheduling.Tests.Display;

/// <summary>Algebraic properties of the recurrence badge and the week strip (Algorithm P11.1).</summary>
public sealed class TC91_DisplayPropertyTests
{
    private static readonly WeekMask OddWeeks = WeekMask.Odd(WeekMask.MaxWeeks);
    private static readonly WeekMask EvenWeeks = WeekMask.Even(WeekMask.MaxWeeks);

    [GenesisProperty]
    public bool TC_11_the_badge_kind_follows_the_mask_and_the_period(WeekMask mask, NonEmptyMask period)
    {
        var p = period.Mask;
        var badge = RecurrenceBadge.Derive(mask, p, "P", 1);
        var expected =
            mask.Count == 1 ? BadgeKind.Single
            : mask.IsEmpty || !mask.IsSubsetOf(p) ? BadgeKind.Custom
            : mask == p ? BadgeKind.Weekly
            : mask == (p & OddWeeks) || mask == (p & EvenWeeks) ? BadgeKind.Biweekly
            : BadgeKind.Custom;
        return badge.Kind == expected && badge.WeekCount == mask.Count;
    }

    [GenesisProperty]
    public bool TC_11_a_biweekly_badge_names_the_parity_whose_weeks_it_holds(WeekMask mask, NonEmptyMask period)
    {
        var badge = RecurrenceBadge.Derive(mask, period.Mask, "P", 1);
        return badge.Kind != BadgeKind.Biweekly
            || (badge.Parity == RecurrenceBadge.OddParity && mask == (period.Mask & OddWeeks))
            || (badge.Parity == RecurrenceBadge.EvenParity && mask == (period.Mask & EvenWeeks));
    }

    [GenesisProperty]
    public bool TC_11_only_weekly_and_biweekly_badges_carry_the_period_and_the_doubling(WeekMask mask, NonEmptyMask period, SingleWeek meetings)
    {
        var badge = RecurrenceBadge.Derive(mask, period.Mask, "P", meetings.Week);
        var regular = badge.Kind is BadgeKind.Weekly or BadgeKind.Biweekly;
        return regular
            ? badge.Period == "P" && badge.Doubled == (meetings.Week >= 2) && badge.SingleWeek is null
            : badge.Period is null && !badge.Doubled && badge.SingleWeek == (badge.Kind == BadgeKind.Single ? mask.FirstWeek : null);
    }

    [GenesisProperty]
    public bool TC_11_the_strip_has_one_cell_per_week_matching_the_mask(WeekMask mask, WeekCount weeks)
    {
        var strip = WeekStrip.Derive(mask, weeks.Value, null);
        return strip.Cells.Length == weeks.Value
            && strip.Cells.Select((active, i) => active == mask.Contains(i + 1)).All(ok => ok)
            && strip.ModuleSeparatorAfter is null;
    }

    [GenesisProperty]
    public bool TC_11_the_module_separator_follows_week_7_only_when_a_later_week_exists(WeekMask mask, WeekCount weeks) =>
        WeekStrip.Derive(mask, weeks.Value, "M2").ModuleSeparatorAfter == (weeks.Value > 7 ? 7 : null);

    [GenesisProperty]
    public bool TC_11_weeks_outside_the_strip_are_exactly_those_after_the_week_count(WeekMask mask, WeekCount weeks) =>
        WeekStrip.HasWeeksOutside(mask, weeks.Value) == mask.Weeks().Any(week => week > weeks.Value);
}
