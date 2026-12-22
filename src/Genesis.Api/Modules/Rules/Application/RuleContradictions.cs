using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Rules.Domain;
using Genesis.Api.Modules.Rules.Persistence;
using Genesis.Contracts.Rules;
using Genesis.Scheduling.Rules;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Rules.Application;

/// <summary>
/// Reads the active rules of the targets in question and runs the pure combination and contradiction logic of
/// <c>Genesis.Scheduling</c> on them (D-32, D-33), the logic the preflight of the engine reuses. A rule whose target is gone is
/// never part of it.
/// </summary>
internal static class RuleContradictions
{
    /// <summary>The active rules of the semester on <paramref name="targets"/>, owned by any faculty; the targets that no longer exist are left out by the caller.</summary>
    public static async Task<IReadOnlyList<SchedulingRule>> ActiveOnAsync(RulesDbContext db, Guid semesterId, IReadOnlyCollection<(string Kind, Guid Id)> targets, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(targets);

        if (targets.Count == 0)
        {
            return [];
        }

        var ids = targets.Select(t => t.Id).Distinct().ToArray();
        var wanted = targets.ToHashSet();
        var rows = await db.Rules.AsNoTracking().Where(r => r.SemesterId == semesterId && r.IsActive && ids.Contains(r.TargetId)).ToListAsync(ct);
        return [.. rows.Where(r => wanted.Contains((r.TargetKind, r.TargetId)))];
    }

    /// <summary>
    /// The active rules of the semester whose target still exists and the hard contradictions among them, each target checked with
    /// the rules of its ancestors in the hierarchy (<see cref="RuleTargets.AncestorsAsync"/>). The answer for a rule that is not on a
    /// teacher: a rule on a faculty, a programme, a component or a group meets the rules of the targets below it.
    /// </summary>
    public static async Task<(IReadOnlyList<SchedulingRule> Active, IReadOnlyList<RuleContradiction> Found)> InSemesterAsync(
        IUnitOfWorkScope scope, RulesDbContext db, RuleTargets targets, Guid semesterId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(targets);

        var rows = await db.Rules.AsNoTracking().Where(r => r.SemesterId == semesterId && r.IsActive).ToListAsync(ct);
        var existing = await targets.ExistingAsync(scope, rows.Select(r => (r.TargetKind, r.TargetId)), ct);
        var active = rows.Where(r => existing.Contains((r.TargetKind, r.TargetId))).ToList();
        var hardTargets = active
            .Where(r => r.Strength == RuleStrengths.Hard && r.TargetKind != RuleTargetKinds.Teacher)
            .Select(r => (r.TargetKind, r.TargetId))
            .Distinct()
            .ToList();
        var ancestors = hardTargets.Count > 1
            ? await targets.AncestorsAsync(scope, hardTargets, ct)
            : new Dictionary<RuleTarget, IReadOnlyList<RuleTarget>>();
        return (active, RuleContradictionDetector.Detect(ToInputs(active), ancestors));
    }

    /// <summary>The rules in the form the combination logic reads.</summary>
    public static IReadOnlyList<RuleInput> ToInputs(IEnumerable<SchedulingRule> rules) =>
        [.. rules.Select(r => new RuleInput(
            r.Id,
            r.FacultyId,
            r.TargetKind,
            r.TargetId,
            r.Strength == RuleStrengths.Soft ? RuleStrength.Soft : RuleStrength.Hard,
            RuleTypeCatalog.Find(r.RuleType) is { } type ? RuleTypeCatalog.ToScheduling(type, r.ParamsJson) : new RuleParameters.Other(r.RuleType)))];

    /// <summary>The hard contradictions among the rules, per target and without the hierarchy: enough for the rules of teachers, which have none.</summary>
    public static IReadOnlyList<RuleContradiction> Detect(IReadOnlyList<RuleInput> inputs) => RuleContradictionDetector.Detect(inputs);

    /// <summary>The combination of the rules of one effective target; the list must hold one target's rules.</summary>
    public static CombinedConstraints Combine(IReadOnlyList<RuleInput> inputsOfOneTarget) => RuleCombiner.Combine(inputsOfOneTarget);

    /// <summary>
    /// The contradictions of <paramref name="contradictions"/> a rule is part of, each with the other rules and their owner
    /// faculties, the form every faculty involved reads in <c>RuleDto.Contradictions</c>.
    /// </summary>
    public static IReadOnlyList<RuleContradictionDto> For(Guid ruleId, IReadOnlyList<RuleContradiction> contradictions, IReadOnlyDictionary<Guid, Guid> ownerOfRule)
    {
        ArgumentNullException.ThrowIfNull(contradictions);
        ArgumentNullException.ThrowIfNull(ownerOfRule);

        return [.. contradictions
            .Where(c => c.RuleIds.Contains(ruleId))
            .Select(c => new RuleContradictionDto(
                c.Kind,
                [.. c.RuleIds.Where(id => id != ruleId).Select(id => new RuleContradictionPartyDto(id, ownerOfRule.GetValueOrDefault(id)))]))];
    }
}
