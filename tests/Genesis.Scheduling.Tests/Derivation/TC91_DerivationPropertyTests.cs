using System.Collections.Immutable;
using Genesis.Scheduling.Derivation;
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
    public bool PT_08_derived_series_conserve_sessions(ComponentCase c) =>
        Derive(c).Sum(s => s.MaskDomain[0].Count) == c.SessionCount;

    [GenesisProperty]
    public bool PT_08_every_derived_mask_is_inside_the_period(ComponentCase c) =>
        Derive(c).All(s => s.MaskDomain.All(m => m.IsSubsetOf(c.Period)));

    [GenesisProperty]
    public bool PT_08_ordinals_are_consecutive_from_one(ComponentCase c) =>
        Derive(c).Select(s => s.Ordinal).SequenceEqual(Enumerable.Range(1, Derive(c).Length));

    [GenesisProperty]
    public bool PT_08_odd_length_contiguous_period_has_a_single_option(ComponentCase c)
    {
        if (!c.Contiguous || c.Period.Count % 2 == 0)
        {
            return true;
        }

        return Derive(c).Where(s => s.Pattern == SeriesPattern.Biweekly).All(s => s.MaskDomain.Length == 1);
    }

    [GenesisProperty]
    public bool PT_08_derivation_is_deterministic(ComponentCase c) =>
        SeriesDerivation.Derive(c.Request()) == SeriesDerivation.Derive(c.Request());

    [GenesisProperty]
    public bool PT_16_biweekly_on_a_contiguous_period_has_disjoint_options_covering_it(ComponentCase c)
    {
        if (!c.Contiguous)
        {
            return true;
        }

        var series = Derive(c, RecurrencePolicy.Biweekly).Single();
        var domain = series.MaskDomain;
        if (c.Period.Count % 2 == 1)
        {
            return domain.Length == 1;
        }

        return domain.Length == 2
            && (domain[0] & domain[1]).IsEmpty
            && (domain[0] | domain[1]) == c.Period;
    }

    [GenesisProperty]
    public bool PT_16_free_biweekly_keeps_at_least_half_of_any_period(ComponentCase c) =>
        Derive(c, RecurrencePolicy.Biweekly).Single().MaskDomain.All(m => 2 * m.Count >= c.Period.Count);
}
