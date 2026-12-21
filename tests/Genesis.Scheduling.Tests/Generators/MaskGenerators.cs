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

/// <summary>
/// FsCheck generators for the week mask domain; registered through GenesisPropertyAttribute. The mask generator is
/// biased towards the edges (empty, all 63 weeks, one week, sparse masks, weeks 62 and 63 next to the forbidden bit 63,
/// contiguous periods with a few holes) and keeps a share of dense random masks.
/// </summary>
public static class MaskGenerators
{
    private static readonly Gen<int> AnyWeek = Gen.Choose(1, WeekMask.MaxWeeks);

    /// <summary>Uniform random bits, about 31 weeks on average.</summary>
    public static Gen<WeekMask> Dense { get; } =
        Gen.Choose(0, int.MaxValue).Three().Select(t =>
            new WeekMask(((((ulong)(uint)t.Item1 << 42) ^ ((ulong)(uint)t.Item2 << 21) ^ (uint)t.Item3)) & WeekMask.AllWeeks));

    /// <summary>One to five random weeks: the realistic size of a short custom series.</summary>
    public static Gen<WeekMask> Sparse { get; } =
        Gen.Choose(1, 5).SelectMany(n => AnyWeek.ListOf(n)).Select(weeks => WeekMask.FromWeeks(weeks));

    public static Gen<ContiguousPeriod> Contiguous { get; } =
        Gen.Frequency(
            (1, Gen.Elements(new ContiguousPeriod(1, 14), new ContiguousPeriod(1, 7), new ContiguousPeriod(8, 14), new ContiguousPeriod(1, 63), new ContiguousPeriod(63, 63), new ContiguousPeriod(62, 63))),
            (6, AnyWeek.SelectMany(first => Gen.Choose(first, WeekMask.MaxWeeks).Select(last => new ContiguousPeriod(first, last)))));

    /// <summary>A contiguous period minus one to three of its weeks, for example 14 weeks with a holiday week; may be empty.</summary>
    public static Gen<WeekMask> RangeWithHoles { get; } =
        Contiguous.SelectMany(period =>
            Gen.Choose(1, 3).SelectMany(k => Gen.Choose(period.First, period.Last).ListOf(k))
                .Select(holes => period.Mask.Except(WeekMask.FromWeeks(holes))));

    /// <summary>Weeks 62 and/or 63 together with a sparse or dense rest.</summary>
    public static Gen<WeekMask> HighEdge { get; } =
        Gen.Elements(WeekMask.FromWeek(62), WeekMask.FromWeek(63), WeekMask.Range(62, 63))
            .Zip(Gen.OneOf(Gen.Constant(WeekMask.Empty), Sparse, Dense), (edge, rest) => edge | rest);

    public static Gen<WeekMask> AnyMask { get; } =
        Gen.Frequency(
            (1, Gen.Constant(WeekMask.Empty)),
            (1, Gen.Constant(WeekMask.All)),
            (2, AnyWeek.Select(WeekMask.FromWeek)),
            (2, Contiguous.Select(c => c.Mask)),
            (2, RangeWithHoles),
            (3, Sparse),
            (1, HighEdge),
            (3, Dense));

    public static Gen<NonEmptyMask> NonEmpty { get; } =
        AnyMask.Where(m => !m.IsEmpty).Select(m => new NonEmptyMask(m));

    public static Gen<SingleWeek> SingleBit { get; } =
        AnyWeek.Select(w => new SingleWeek(w));

    public static Gen<WeekCount> Counts { get; } =
        Gen.Frequency(
            (1, Gen.Elements(1, 7, 8, 14, 62, 63)),
            (4, Gen.Choose(1, WeekMask.MaxWeeks))).Select(n => new WeekCount(n));

    /// <summary>Smaller masks: the empty mask, then the mask with one of its weeks cleared, highest week first.</summary>
    public static IEnumerable<WeekMask> ShrinkMask(WeekMask mask)
    {
        if (mask.Count > 1)
        {
            yield return WeekMask.Empty;
        }

        foreach (var week in mask.Weeks().Reverse())
        {
            yield return mask.Except(WeekMask.FromWeek(week));
        }
    }

    /// <summary>Shorter periods, still contiguous: moved to week 1, then one week shorter at either end.</summary>
    public static IEnumerable<ContiguousPeriod> ShrinkPeriod(ContiguousPeriod period)
    {
        if (period.First > 1)
        {
            yield return new ContiguousPeriod(1, period.Last - period.First + 1);
        }

        if (period.Last > period.First)
        {
            yield return new ContiguousPeriod(period.First, period.Last - 1);
            yield return new ContiguousPeriod(period.First + 1, period.Last);
        }
    }

    /// <summary>Smaller positive integers towards 1.</summary>
    public static IEnumerable<int> ShrinkPositive(int value)
    {
        if (value > 1)
        {
            yield return 1;
        }

        if (value > 3)
        {
            yield return value / 2;
        }

        if (value > 2)
        {
            yield return value - 1;
        }
    }
}

/// <summary>Arbitrary instances so property parameters of these types are generated, with shrinkers.</summary>
public static class MaskArbitraries
{
    public static Arbitrary<WeekMask> Masks() => Arb.From(MaskGenerators.AnyMask, MaskGenerators.ShrinkMask);

    public static Arbitrary<ContiguousPeriod> ContiguousPeriods() => Arb.From(MaskGenerators.Contiguous, MaskGenerators.ShrinkPeriod);

    public static Arbitrary<NonEmptyMask> NonEmptyMasks() =>
        Arb.From(MaskGenerators.NonEmpty, m => MaskGenerators.ShrinkMask(m.Mask).Where(s => !s.IsEmpty).Select(s => new NonEmptyMask(s)));

    public static Arbitrary<SingleWeek> SingleWeeks() =>
        Arb.From(MaskGenerators.SingleBit, s => MaskGenerators.ShrinkPositive(s.Week).Select(w => new SingleWeek(w)));

    public static Arbitrary<WeekCount> WeekCounts() =>
        Arb.From(MaskGenerators.Counts, c => MaskGenerators.ShrinkPositive(c.Value).Select(n => new WeekCount(n)));
}
