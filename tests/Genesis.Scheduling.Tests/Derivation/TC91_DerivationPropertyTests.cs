using System.Collections.Immutable;
using Genesis.Scheduling.Derivation;
using Genesis.Scheduling.Model;
using Genesis.Scheduling.Tests.Generators;
using Genesis.Scheduling.Tests.Infrastructure;

namespace Genesis.Scheduling.Tests.Derivation;

public sealed class TC91_DerivationPropertyTests
{
    private static ImmutableArray<DerivedSeries> Derive(ComponentCase c, RecurrencePolicy policy = RecurrencePolicy.Derived)
    {
        var result = SeriesDerivation.Derive(c.Request(policy));
        return result.IsSuccess ? result.Series : throw new InvalidOperationException(result.Error!.Message);
    }

    [GenesisProperty]
    public bool PT_08_derived_series_conserve_sessions(ComponentCase c)
    {
        var series = Derive(c);
        return series.All(s => s.MaskDomain.Length > 0 && s.MaskDomain.All(m => m.Count == s.MaskDomain[0].Count))
            && series.Sum(s => s.MaskDomain[0].Count) == c.SessionCount;
    }

    [GenesisProperty]
    public bool PT_08_every_derived_mask_is_inside_the_period(ComponentCase c) =>
        Derive(c).All(s => s.MaskDomain.All(m => m.IsSubsetOf(c.Period)));

    [GenesisProperty]
    public bool PT_08_ordinals_are_consecutive_from_one(ComponentCase c) =>
        Derive(c).Select(s => s.Ordinal).SequenceEqual(Enumerable.Range(1, Derive(c).Length));

    /// <summary>
    /// An odd-length contiguous period of at least three weeks and N = k·W + r with 1 &lt;= r &lt; W, so every case
    /// has a remainder; r = (W ± 1) / 2 is case B and must give a single biweekly option.
    /// </summary>
    [GenesisProperty]
    public bool PT_08_odd_length_contiguous_period_has_a_single_option(ContiguousPeriod seed, SingleWeek pick)
    {
        var first = Math.Min(seed.First, WeekMask.MaxWeeks - 2);
        var last = Math.Max(seed.Last, first + 2);
        if ((last - first + 1) % 2 == 0)
        {
            last--;
        }

        var period = WeekMask.Range(first, last);
        var width = period.Count;
        var rest = ((pick.Week - 1) % (width - 1)) + 1;
        var n = ((pick.Week % 4) * width) + rest;
        var biweekly = Derive(new ComponentCase(n, period, true)).Where(s => s.Pattern == SeriesPattern.Biweekly).ToList();

        var caseB = rest == width / 2 || rest == (width + 1) / 2;
        return biweekly.All(s => s.MaskDomain.Length == 1) && (!caseB || biweekly.Count == 1);
    }

    [GenesisProperty]
    public bool PT_08_derivation_does_not_depend_on_thread_or_culture(ComponentCase c) =>
        DerivationTestSupport.DeriveOnAnotherThreadAndCulture(c.RequestWithChoices(RecurrencePolicy.Derived))
            == SeriesDerivation.Derive(c.RequestWithChoices(RecurrencePolicy.Derived));

    [GenesisProperty]
    public bool PT_16_biweekly_on_a_contiguous_period_has_disjoint_options_covering_it(ContiguousPeriod period)
    {
        var domain = Derive(new ComponentCase(1, period.Mask, true), RecurrencePolicy.Biweekly).Single().MaskDomain;
        if (period.Mask.Count % 2 == 1)
        {
            return domain.Length == 1;
        }

        return domain.Length == 2
            && (domain[0] & domain[1]).IsEmpty
            && (domain[0] | domain[1]) == period.Mask;
    }

    [GenesisProperty]
    public bool PT_16_free_biweekly_keeps_at_least_half_of_any_period(ComponentCase c) =>
        Derive(c, RecurrencePolicy.Biweekly).Single().MaskDomain.All(m => 2 * m.Count >= c.Period.Count);

    private static WeekMask ParityWeeks(WeekMask period, ParityChoice parity) =>
        (parity == ParityChoice.Odd ? WeekMask.Odd(WeekMask.MaxWeeks) : WeekMask.Even(WeekMask.MaxWeeks)) & period;

    [GenesisProperty]
    public bool PT_08_a_fixed_parity_either_conserves_sessions_on_its_weeks_or_is_refused(ComponentCase c)
    {
        if (c.Parity == ParityChoice.Free)
        {
            return true;
        }

        var result = SeriesDerivation.Derive(c.RequestWithChoices(RecurrencePolicy.Derived));
        var rest = c.SessionCount % c.Period.Count;
        var parityWeeks = ParityWeeks(c.Period, c.Parity);
        if (rest != 0 && parityWeeks.Count != rest)
        {
            return result.Error?.Code == "derivation.parity_count_mismatch" && result.Series.IsEmpty;
        }

        return result.IsSuccess
            && result.Series.Sum(s => s.MaskDomain.Single().Count) == c.SessionCount
            && (rest == 0 || result.Series[^1].MaskDomain.Single() == parityWeeks);
    }

    [GenesisProperty]
    public bool PT_16_a_fixed_parity_biweekly_is_the_parity_weeks_of_the_period_or_refused(ComponentCase c)
    {
        if (c.Parity == ParityChoice.Free)
        {
            return true;
        }

        var result = SeriesDerivation.Derive(c.RequestWithChoices(RecurrencePolicy.Biweekly));
        var parityWeeks = ParityWeeks(c.Period, c.Parity);
        return parityWeeks.IsEmpty
            ? result.Error?.Code == "derivation.parity_count_mismatch"
            : result.IsSuccess && result.Series.Single().MaskDomain.Single() == parityWeeks;
    }

    [GenesisProperty]
    public bool PT_08_custom_policy_keeps_a_non_empty_mask_inside_the_period_and_refuses_the_rest(ComponentCase c)
    {
        var result = SeriesDerivation.Derive(c.RequestWithChoices(RecurrencePolicy.Custom));
        return c.ExplicitMask switch
        {
            null or { IsEmpty: true } => result.Error?.Code == "derivation.custom_mask_empty",
            { } mask when !mask.IsSubsetOf(c.Period) => result.Error?.Code == "derivation.custom_mask_outside_period",
            { } mask => result.IsSuccess
                && result.Series.Single() is { Pattern: SeriesPattern.Custom, Ambiguous: false } series
                && series.MaskDomain.Single() == mask,
        };
    }

    [GenesisProperty]
    public bool PT_08_weekly_policy_ignores_parity_and_explicit_mask(ComponentCase c) =>
        SeriesDerivation.Derive(c.RequestWithChoices(RecurrencePolicy.Weekly)) == SeriesDerivation.Derive(c.Request(RecurrencePolicy.Weekly));
}
