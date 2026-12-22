using Genesis.Api.Infrastructure.Persistence;
using Genesis.Contracts.Rules;
using Genesis.Scheduling.Rules;

namespace Genesis.Api.Modules.Rules.Public;

/// <summary>A rule with the entity tag its changes need.</summary>
/// <param name="Rule">The rule in its API form.</param>
/// <param name="ETag">The row's entity tag.</param>
public sealed record RuleInfo(RuleDto Rule, string ETag);

/// <summary>The answer of a write of a rule with the entity tag of the stored row.</summary>
/// <param name="Result">The rule, the impact estimate and the warnings.</param>
/// <param name="ETag">The row's entity tag.</param>
public sealed record RuleWriteInfo(RuleWriteResultDto Result, string ETag);

/// <summary>The rules the caller may see with the entity tag of the list.</summary>
/// <param name="List">The rules and, for one teacher, their combination.</param>
/// <param name="ETag">The tag of the list for this caller and this query.</param>
public sealed record RuleListInfo(RuleListDto List, string ETag);

/// <summary>What a list of rules is filtered by.</summary>
/// <param name="Semester">The semester; required.</param>
/// <param name="TargetKind">Only rules on this kind of target.</param>
/// <param name="TargetId">Only rules on this target.</param>
/// <param name="Faculty">Only the rules a faculty sees: those it owns and those on teachers affiliated with it.</param>
/// <param name="Strength"><c>hard</c> or <c>soft</c>.</param>
public sealed record RuleQuery(Guid? Semester, string? TargetKind, Guid? TargetId, Guid? Faculty, string? Strength);

/// <summary>
/// The scheduling rules for the other modules (D-03, P05 section 6.1): the import and the checklist. Every method works inside the
/// caller's transaction and row-level-security context and never opens a unit of work of its own; the endpoints apply the same
/// validators through it. Writes check that the caller is the secretariat of the owner faculty, are not committed (the caller
/// commits its unit of work) and record what they change in the audit trail.
/// </summary>
public interface IRuleService
{
    /// <summary>Adds a rule after the same validation as <c>POST /rules</c>: the type, the parameters, the target and the strength.</summary>
    Task<RulesResult<RuleWriteInfo>> CreateAsync(IUnitOfWorkScope scope, RuleCreate create, CancellationToken ct);

    /// <summary>
    /// Changes a rule after the same validation as <c>PATCH /rules/{id}</c>. When <paramref name="precondition"/> is given it is
    /// called with the rule's current entity tag and may refuse the change.
    /// </summary>
    Task<RulesResult<RuleWriteInfo>> UpdateAsync(
        IUnitOfWorkScope scope,
        Guid id,
        RulePatch patch,
        Func<string, RulesFailure?>? precondition,
        CancellationToken ct);

    /// <summary>Deletes a rule of the caller's faculty; <paramref name="precondition"/> as for <see cref="UpdateAsync"/>.</summary>
    Task<RulesResult<bool>> DeleteAsync(IUnitOfWorkScope scope, Guid id, Func<string, RulesFailure?>? precondition, CancellationToken ct);

    /// <summary>One rule with its tag, or 404; a rule the caller may not see is 404 too.</summary>
    Task<RulesResult<RuleInfo>> GetAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct);

    /// <summary>The rules the caller may see, as <c>GET /rules</c> returns them.</summary>
    Task<RulesResult<RuleListInfo>> ListAsync(IUnitOfWorkScope scope, RuleQuery query, string queryString, CancellationToken ct);

    /// <summary>The rules the caller may see on one target in the semester.</summary>
    Task<IReadOnlyList<RuleDto>> ListForTargetAsync(IUnitOfWorkScope scope, Guid semesterId, string targetKind, Guid targetId, CancellationToken ct);

    /// <summary>
    /// The hard contradictions in the semester that involve at least one active rule of the faculty, with the rules and the owner
    /// faculties of each; the checklist shows them to every faculty named in them (D-33). Rules whose target no longer exists are left out.
    /// </summary>
    Task<IReadOnlyList<RuleContradiction>> ContradictionsForFacultyAsync(IUnitOfWorkScope scope, Guid facultyId, Guid semesterId, CancellationToken ct);

    /// <summary>The number of active rules the faculty owns in the semester.</summary>
    Task<int> CountForFacultyAsync(IUnitOfWorkScope scope, Guid facultyId, Guid semesterId, CancellationToken ct);
}
