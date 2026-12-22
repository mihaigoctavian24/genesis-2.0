using System.Globalization;
using FsCheck;
using FsCheck.Fluent;
using Genesis.Scheduling.Rules;

namespace Genesis.Scheduling.Tests.Generators;

/// <summary>A generated rule list for one or two targets and a permutation key per rule, so a shuffle is reproducible.</summary>
public sealed record RuleSet(IReadOnlyList<RuleInput> Rules, IReadOnlyList<int> ShuffleKeys)
{
    public IReadOnlyList<RuleInput> Shuffled() =>
        [.. Rules.Zip(ShuffleKeys).OrderBy(p => p.Second).ThenBy(p => p.First.RuleId).Select(p => p.First)];

    /// <summary>The rules grouped by target, the form <see cref="RuleCombiner.Combine"/> takes (one target's rules per call).</summary>
    public IEnumerable<IReadOnlyList<RuleInput>> ByTarget() =>
        Rules.GroupBy(r => (r.TargetKind, r.TargetId)).Select(g => (IReadOnlyList<RuleInput>)[.. g]);

    public override string ToString() =>
        string.Join("; ", Rules.Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.RuleId.ToString()[..4]}/{r.Strength}/{r.Parameters}")));
}

/// <summary>FsCheck generators for rule inputs: all parameter families in valid ranges, 1..4 faculties.</summary>
public static class RuleGenerators
{
    private static readonly Guid[] Faculties = [.. Enumerable.Range(1, 4).Select(i => new Guid(i, 0, 0, [0, 0, 0, 0, 0, 0, 0, 1]))];
    /// <summary>The two targets a generated set uses; the second is a child of the first in the hierarchy properties.</summary>
    public static IReadOnlyList<Guid> Targets { get; } = [.. Enumerable.Range(1, 2).Select(i => new Guid(0, 0, (short)i, [0, 0, 0, 0, 0, 0, 0, 2]))];

    private static Gen<int> Day { get; } = Gen.Choose(1, 7);

    private static Gen<int> Clock { get; } = Gen.Choose(7 * 12, (22 * 12) - 1).Select(t => t * 5);

    private static Gen<(int From, int To)> Window { get; } =
        from start in Clock
        from length in Gen.Choose(1, 40)
        select (start, Math.Min(start + (length * 5), 22 * 60));

    private static Gen<IReadOnlyList<int>> Days { get; } =
        Gen.SubListOf(Enumerable.Range(1, 7)).Select(d => (IReadOnlyList<int>)[.. d]);

    private static Gen<RuleParameters> Parameters { get; } =
        Gen.OneOf(
            Gen.Choose(1, 12).Select(h => (RuleParameters)new RuleParameters.MaxHoursPerDay(h)),
            Gen.Choose(1, 7).Select(d => (RuleParameters)new RuleParameters.MaxDays(d)),
            Gen.Choose(1, 24).Select(m => (RuleParameters)new RuleParameters.NoGapsOver(m * 5)),
            Day.Select(d => (RuleParameters)new RuleParameters.DayOff(d)),
            Day.Select(d => (RuleParameters)new RuleParameters.FreeDay(d)),
            Days.Select(d => (RuleParameters)new RuleParameters.FixedDays(d)),
            Gen.Frequency((1, Gen.Constant<int?>(null)), (3, Day.Select(d => (int?)d)))
                .SelectMany(day => Window.Select(w => (RuleParameters)new RuleParameters.BlockedWindow(day, w.From, w.To))),
            Days.SelectMany(days => Window.Select(w => (RuleParameters)new RuleParameters.AllowedWindow(days, w.From, w.To))),
            Clock.Select(m => (RuleParameters)new RuleParameters.NotBefore(m)),
            Gen.Constant<RuleParameters>(new RuleParameters.Other("room_pin")));

    public static Gen<RuleSet> RuleSets { get; } =
        from count in Gen.Choose(1, 12)
        from faculties in Gen.Choose(1, 4)
        from twoTargets in Gen.Elements(false, true)
        from parameters in Parameters.ListOf(count)
        from facultyPicks in Gen.Choose(0, faculties - 1).ListOf(count)
        from targetPicks in Gen.Choose(0, twoTargets ? 1 : 0).ListOf(count)
        from strengths in Gen.Frequency((3, Gen.Constant(RuleStrength.Hard)), (1, Gen.Constant(RuleStrength.Soft))).ListOf(count)
        from keys in Gen.Choose(0, 1000).ListOf(count)
        select new RuleSet(
            [.. parameters.Select((p, i) => new RuleInput(
                new Guid(i + 1, 0, 0, [0, 0, 0, 0, 0, 0, 0, 3]),
                Faculties[facultyPicks[i]],
                "teacher",
                Targets[targetPicks[i]],
                strengths[i],
                p))],
            [.. keys]);

    public static IEnumerable<RuleSet> Shrink(RuleSet set) =>
        set.Rules.Count <= 1
            ? []
            : Enumerable.Range(0, set.Rules.Count).Select(skip => new RuleSet(
                [.. set.Rules.Where((_, i) => i != skip)],
                [.. set.ShuffleKeys.Where((_, i) => i != skip)]));
}

/// <summary>Arbitrary instances so property parameters of rule types are generated.</summary>
public static class RuleArbitraries
{
    public static Arbitrary<RuleSet> RuleSets() => Arb.From(RuleGenerators.RuleSets, RuleGenerators.Shrink);
}
