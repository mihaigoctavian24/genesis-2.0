using Genesis.Api.Infrastructure.Auth;

namespace Genesis.Api.Modules.Availability.Application;

/// <summary>
/// What the caller may do with one teacher (D-27, D-28). A teacher is shared by the whole university, so the faculty check is the
/// intersection of the faculties the caller's secretariat grants hold with the faculties the teacher is affiliated with; it
/// never asks about one faculty at a time through <c>HasRoleAsync</c>. The general secretariat and the administrators manage
/// every teacher but only read the availability.
/// </summary>
internal sealed class TeacherAccess(ICallerContext caller)
{
    private static readonly string[] Institutional = [AppRoles.Admin, AppRoles.GeneralSecretariat];

    /// <summary>Whether the caller is the general secretariat or an administrator (effective: with a second factor).</summary>
    public async Task<bool> IsInstitutionalAsync(CancellationToken ct) => await caller.IsInAnyRoleAsync(Institutional, ct);

    /// <summary>The faculties whose secretariat the caller is.</summary>
    public async Task<IReadOnlyList<Guid>> SecretariatFacultiesAsync(CancellationToken ct) =>
        await caller.FacultyIdsForAsync(AppRoles.FacultySecretariat, ct);

    /// <summary>Whether the caller is the secretariat of <paramref name="facultyId"/>.</summary>
    public async Task<bool> ManagesFacultyAsync(Guid facultyId, CancellationToken ct) =>
        (await SecretariatFacultiesAsync(ct)).Contains(facultyId);

    /// <summary>Whether the account <paramref name="userId"/> is the caller's.</summary>
    public bool IsCaller(Guid? userId) => userId is { } user && user == caller.UserId;

    /// <summary>The caller's standing towards a teacher affiliated with <paramref name="affiliations"/> and linked to <paramref name="teacherUserId"/>.</summary>
    public async Task<TeacherStanding> StandingAsync(IReadOnlySet<Guid> affiliations, Guid? teacherUserId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(affiliations);

        var secretariat = await SecretariatFacultiesAsync(ct);
        return new TeacherStanding(
            await IsInstitutionalAsync(ct),
            secretariat.Count,
            secretariat.Any(affiliations.Contains),
            IsCaller(teacherUserId));
    }
}

/// <summary>The caller's standing towards one teacher.</summary>
/// <param name="Institutional">The general secretariat or an administrator.</param>
/// <param name="SecretariatFaculties">How many faculties the caller is the secretariat of.</param>
/// <param name="AffiliatedSecretariat">The caller is the secretariat of a faculty the teacher is affiliated with.</param>
/// <param name="IsSelf">The caller is the teacher.</param>
internal sealed record TeacherStanding(bool Institutional, int SecretariatFaculties, bool AffiliatedSecretariat, bool IsSelf)
{
    /// <summary>The caller may change the teacher's administrative data.</summary>
    public bool CanManage => Institutional || AffiliatedSecretariat;

    /// <summary>The caller may read the teacher at all.</summary>
    public bool CanRead => Institutional || SecretariatFaculties > 0 || IsSelf;

    /// <summary>The caller may see the teacher's e-mail address.</summary>
    public bool CanSeeEmail => Institutional || AffiliatedSecretariat || IsSelf;

    /// <summary>The caller may replace the teacher's availability: the teacher and an affiliated secretariat.</summary>
    public bool CanEditAvailability => IsSelf || AffiliatedSecretariat;
}
