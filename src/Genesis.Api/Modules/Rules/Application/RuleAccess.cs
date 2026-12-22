using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Modules.Availability.Public;

namespace Genesis.Api.Modules.Rules.Application;

/// <summary>
/// What the caller may do with rules (D-31). Writing is the secretariat of the owner faculty alone, through
/// <see cref="IFacultyScopeAuthorizer"/>; reading follows <see cref="RuleViewer"/>. It never asks about one faculty through
/// <c>HasRoleAsync</c>: a rule on a shared teacher is visible to every faculty the teacher is affiliated with.
/// </summary>
internal sealed class RuleAccess(ICallerContext caller, IFacultyScopeAuthorizer faculty)
{
    private static readonly string[] Institutional = [AppRoles.Admin, AppRoles.GeneralSecretariat];

    /// <summary>Whether the caller is the secretariat of <paramref name="facultyId"/>.</summary>
    public async Task<bool> CanManageAsync(Guid facultyId, CancellationToken ct) => await faculty.CanManageAsync(facultyId, ct);

    /// <summary>The faculties whose secretariat the caller is.</summary>
    public async Task<IReadOnlyList<Guid>> SecretariatFacultiesAsync(CancellationToken ct) =>
        await caller.FacultyIdsForAsync(AppRoles.FacultySecretariat, ct);

    /// <summary>What the caller may read.</summary>
    public async Task<RuleViewer> ViewerAsync(CancellationToken ct) =>
        new(
            await caller.IsInAnyRoleAsync(Institutional, ct),
            (await caller.FacultyIdsForAsync(AppRoles.FacultySecretariat, ct)).ToHashSet(),
            caller.UserId);
}

/// <summary>
/// The caller as a reader of rules: the general secretariat and the administrators read every rule, a faculty secretariat the rules
/// of its faculty and those on teachers affiliated with it, a teacher the rules on themselves (SRS-RUL-04).
/// </summary>
/// <param name="Institutional">The general secretariat or an administrator.</param>
/// <param name="Faculties">The faculties whose secretariat the caller is.</param>
/// <param name="UserId">The caller's account.</param>
internal sealed record RuleViewer(bool Institutional, IReadOnlySet<Guid> Faculties, Guid UserId)
{
    /// <summary>A short description of what the viewer sees, so two viewers with the same view share a list tag and no others do.</summary>
    public string Class =>
        Institutional
            ? "all"
            : $"f:{string.Join(',', Faculties.Order().Select(f => f.ToString("N")))}|u:{UserId:N}";

    /// <summary>Whether the rule of <paramref name="owner"/> on a target is visible; <paramref name="teacher"/> is the affiliations of a teacher target.</summary>
    public bool Sees(Guid owner, TeacherAffiliations? teacher) =>
        Institutional
        || Faculties.Contains(owner)
        || (teacher is not null && (teacher.FacultyIds.Overlaps(Faculties) || teacher.UserId == UserId));
}
