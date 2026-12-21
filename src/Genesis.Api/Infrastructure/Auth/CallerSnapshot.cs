namespace Genesis.Api.Infrastructure.Auth;

/// <summary>The lifecycle state of the caller's account as stored in the database.</summary>
public enum CallerState
{
    Active,
    Suspended,
    Deactivated,
    NotProvisioned,
}

/// <summary>A role grant, with the faculty or program it is scoped to when it has one.</summary>
public sealed record ScopedRole(string Role, Guid? FacultyId, Guid? ProgramId);

/// <summary>
/// What the database says about the caller, read on every request and never taken from the token: account state, e-mail,
/// role grants, the student groups the caller belongs to and the teacher record linked to the account (the id of the
/// teacher row whose <c>user_id</c> is the caller, read by Identity through its read-only teacher reference; null when none).
/// </summary>
public sealed record CallerSnapshot(
    Guid UserId,
    CallerState State,
    string? Email,
    IReadOnlyList<ScopedRole> Roles,
    IReadOnlyList<Guid> StudentGroupIds,
    Guid? TeacherId)
{
    /// <summary>The snapshot of a subject that has no account: no state to trust and nothing to cache.</summary>
    public static CallerSnapshot NotProvisioned(Guid userId) => new(userId, CallerState.NotProvisioned, null, [], [], null);
}
