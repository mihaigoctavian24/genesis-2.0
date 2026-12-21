using Genesis.Api.Infrastructure.Persistence;

namespace Genesis.Api.Infrastructure.Auth;

/// <summary>
/// The one surface services and endpoints use to learn who is calling. Roles are the caller's <em>effective</em> roles:
/// none unless the account is active, and without <c>admin</c> and <c>general_secretariat</c> unless the session is
/// <c>aal2</c>.
/// </summary>
internal interface ICallerContext
{
    /// <summary>The <c>sub</c> claim of the caller.</summary>
    /// <exception cref="InvalidOperationException">No usable <c>sub</c>; unreachable behind the fallback policy.</exception>
    Guid UserId { get; }

    /// <summary>Whether the token says the session passed a second factor (<c>aal == "aal2"</c>); a missing claim is <c>aal1</c>.</summary>
    bool IsAal2 { get; }

    /// <summary>The e-mail address in the token. Never cached: it comes from the current principal.</summary>
    string? TokenEmail { get; }

    /// <summary>The caller's snapshot from the database, read once per request.</summary>
    ValueTask<CallerSnapshot> GetSnapshotAsync(CancellationToken ct);

    /// <summary>The request's row-level-security context; roles are read once per request.</summary>
    Task<RlsContext> GetRlsContextAsync(CancellationToken ct);

    /// <summary>Whether the caller holds at least one of <paramref name="roles"/> (effective roles).</summary>
    Task<bool> IsInAnyRoleAsync(IReadOnlyCollection<string> roles, CancellationToken ct);

    /// <summary>
    /// Whether the caller holds <paramref name="role"/> (effective). With a faculty, the grant must be scoped to that
    /// faculty, or be one of the institution-wide roles (<c>admin</c>, <c>general_secretariat</c>), which hold everywhere;
    /// a teacher or student grant without a faculty holds in no faculty.
    /// </summary>
    ValueTask<bool> HasRoleAsync(string role, Guid? facultyId, CancellationToken ct);

    /// <summary>The faculties in which the caller holds <paramref name="role"/> (effective).</summary>
    ValueTask<IReadOnlyList<Guid>> FacultyIdsForAsync(string role, CancellationToken ct);

    /// <summary>Whether the caller is an active student who belongs to no student group yet.</summary>
    ValueTask<bool> IsStudentWithoutGroupAsync(CancellationToken ct);

    /// <summary>Whether the account has the role in the database at all, before the second-factor filtering.</summary>
    ValueTask<bool> HasRawRoleAsync(string role, CancellationToken ct);
}
