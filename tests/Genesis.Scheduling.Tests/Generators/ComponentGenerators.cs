using FsCheck;
using FsCheck.Fluent;
using Genesis.Scheduling.Derivation;
using Genesis.Scheduling.Model;

namespace Genesis.Scheduling.Tests.Generators;

/// <summary>
/// A component: N in 1..4W over a non-empty period, plus a fixed parity and an explicit mask that only
/// <see cref="RequestWithChoices"/> passes on.
/// </summary>
public sealed record ComponentCase(int SessionCount, WeekMask Period, bool Contiguous, ParityChoice Parity = ParityChoice.Free, WeekMask? ExplicitMask = null)
{
    /// <summary>The request with a free parity and no explicit mask.</summary>
    public DerivationRequest Request(RecurrencePolicy policy = RecurrencePolicy.Derived) =>
        new(SessionCount, Period, policy);

    /// <summary>The request with the generated parity and explicit mask.</summary>
    public DerivationRequest RequestWithChoices(RecurrencePolicy policy) =>
        new(SessionCount, Period, policy, Parity, ExplicitMask);
}

/// <summary>FsCheck generators for components (session count, period, parity, explicit mask).</summary>
public static class ComponentGenerators
{
    private static readonly Gen<ParityChoice> Parities = Gen.Elements(ParityChoice.Free, ParityChoice.Odd, ParityChoice.Even);

    private static Gen<WeekMask?> ExplicitMasks(WeekMask period) =>
        Gen.Frequency(
            (1, Gen.Constant<WeekMask?>(null)),
            (1, Gen.Constant<WeekMask?>(WeekMask.Empty)),
            (4, MaskGenerators.AnyMask.Select(m => (WeekMask?)m.Within(period))),
            (2, MaskGenerators.AnyMask.Select(m => (WeekMask?)m)));

    private static Gen<ComponentCase> For(Gen<WeekMask> periods, bool contiguous) =>
        from period in periods
        from n in Gen.Choose(1, 4 * period.Count)
        from parity in Parities
        from explicitMask in ExplicitMasks(period)
        select new ComponentCase(n, period, contiguous, parity, explicitMask);

    public static Gen<ComponentCase> ContiguousCases { get; } =
        For(MaskGenerators.Contiguous.Select(c => c.Mask), true);

    /// <summary>Non-contiguous periods are mostly realistic: a range with holes or a few scattered weeks.</summary>
    public static Gen<ComponentCase> ArbitraryCases { get; } =
        For(
            Gen.Frequency(
                (3, MaskGenerators.RangeWithHoles),
                (2, MaskGenerators.Sparse),
                (1, MaskGenerators.HighEdge),
                (2, MaskGenerators.AnyMask)).Where(m => !m.IsEmpty),
            false);

    public static Gen<ComponentCase> AnyCases { get; } = Gen.OneOf(ContiguousCases, ArbitraryCases);

    /// <summary>
    /// Smaller cases: a free parity and no explicit mask first, then fewer sessions, then a smaller period that keeps
    /// N within 1..4W (contiguous periods stay contiguous).
    /// </summary>
    public static IEnumerable<ComponentCase> Shrink(ComponentCase c)
    {
        if (c.Parity != ParityChoice.Free || c.ExplicitMask is not null)
        {
            yield return c with { Parity = ParityChoice.Free, ExplicitMask = null };
        }

        foreach (var n in MaskGenerators.ShrinkPositive(c.SessionCount))
        {
            yield return c with { SessionCount = n };
        }

        var periods = c.Contiguous
            ? MaskGenerators.ShrinkPeriod(new ContiguousPeriod(c.Period.FirstWeek!.Value, c.Period.LastWeek!.Value)).Select(p => p.Mask)
            : MaskGenerators.ShrinkMask(c.Period).Where(m => !m.IsEmpty);
        foreach (var period in periods)
        {
            yield return c with
            {
                Period = period,
                SessionCount = Math.Min(c.SessionCount, 4 * period.Count),
                ExplicitMask = c.ExplicitMask?.Within(period),
            };
        }
    }
}

/// <summary>Arbitrary instances so property parameters of component types are generated.</summary>
public static class ComponentArbitraries
{
    public static Arbitrary<ComponentCase> Cases() => Arb.From(ComponentGenerators.AnyCases, ComponentGenerators.Shrink);
}
