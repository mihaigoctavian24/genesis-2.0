using FsCheck;
using FsCheck.Fluent;
using Genesis.Scheduling.Model;

namespace Genesis.Scheduling.Tests.Generators;

/// <summary>A contiguous period Range(First, Last).</summary>
public sealed record ContiguousPeriod(int First, int Last)
{
    public WeekMask Mask => WeekMask.Range(First, Last);
}

/// <summary>A mask with exactly one week.</summary>
public sealed record SingleWeek(int Week)
{
    public WeekMask Mask => WeekMask.FromWeek(Week);
}

/// <summary>A non-empty legal mask (an arbitrary period).</summary>
public sealed record NonEmptyMask(WeekMask Mask);

/// <summary>A semester length in weeks, 1..63.</summary>
public sealed record WeekCount(int Value);

/// <summary>FsCheck generators for the week mask domain; registered through GenesisPropertyAttribute.</summary>
public static class MaskGenerators
{
    public static Gen<WeekMask> AnyMask { get; } =
        Gen.Choose(0, int.MaxValue).Three().Select(t =>
            new WeekMask(((((ulong)(uint)t.Item1 << 42) ^ ((ulong)(uint)t.Item2 << 21) ^ (uint)t.Item3)) & WeekMask.AllWeeks));

    public static Gen<ContiguousPeriod> Contiguous { get; } =
        Gen.Choose(1, WeekMask.MaxWeeks).SelectMany(first =>
            Gen.Choose(first, WeekMask.MaxWeeks).Select(last => new ContiguousPeriod(first, last)));

    public static Gen<NonEmptyMask> NonEmpty { get; } =
        AnyMask.Where(m => !m.IsEmpty).Select(m => new NonEmptyMask(m));

    public static Gen<SingleWeek> SingleBit { get; } =
        Gen.Choose(1, WeekMask.MaxWeeks).Select(w => new SingleWeek(w));

    public static Gen<WeekCount> Counts { get; } =
        Gen.Choose(1, WeekMask.MaxWeeks).Select(n => new WeekCount(n));
}

/// <summary>Arbitrary instances so property parameters of these types are generated.</summary>
public static class MaskArbitraries
{
    public static Arbitrary<WeekMask> Masks() => MaskGenerators.AnyMask.ToArbitrary();

    public static Arbitrary<ContiguousPeriod> ContiguousPeriods() => MaskGenerators.Contiguous.ToArbitrary();

    public static Arbitrary<NonEmptyMask> NonEmptyMasks() => MaskGenerators.NonEmpty.ToArbitrary();

    public static Arbitrary<SingleWeek> SingleWeeks() => MaskGenerators.SingleBit.ToArbitrary();

    public static Arbitrary<WeekCount> WeekCounts() => MaskGenerators.Counts.ToArbitrary();
}
