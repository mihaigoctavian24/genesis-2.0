using FsCheck;
using FsCheck.Fluent;
using Genesis.Scheduling.Derivation;
using Genesis.Scheduling.Model;

namespace Genesis.Scheduling.Tests.Generators;

/// <summary>A derived-policy request: N in 1..4W over a non-empty period.</summary>
public sealed record ComponentCase(int SessionCount, WeekMask Period, bool Contiguous)
{
    public DerivationRequest Request(RecurrencePolicy policy = RecurrencePolicy.Derived) =>
        new(SessionCount, Period, policy);
}

/// <summary>FsCheck generators for components (session count plus period).</summary>
public static class ComponentGenerators
{
    private static Gen<ComponentCase> For(Gen<WeekMask> periods, bool contiguous) =>
        periods.SelectMany(period =>
            Gen.Choose(1, 4 * period.Count).Select(n => new ComponentCase(n, period, contiguous)));

    public static Gen<ComponentCase> ContiguousCases { get; } =
        For(MaskGenerators.Contiguous.Select(c => c.Mask), true);

    public static Gen<ComponentCase> ArbitraryCases { get; } =
        For(MaskGenerators.NonEmpty.Select(m => m.Mask), false);

    public static Gen<ComponentCase> AnyCases { get; } = Gen.OneOf(ContiguousCases, ArbitraryCases);
}

/// <summary>Arbitrary instances so property parameters of component types are generated.</summary>
public static class ComponentArbitraries
{
    public static Arbitrary<ComponentCase> Cases() => ComponentGenerators.AnyCases.ToArbitrary();
}
