using System.Security.Claims;
using Genesis.Api.Infrastructure.Persistence;

namespace Genesis.Api.Infrastructure.Auth;

/// <summary>
/// Builds the request's <see cref="RlsContext"/> and answers role questions from the caller snapshot in the database
/// plus the <c>aal</c> claim of the token; one instance per request. Roles never come from the token.
/// </summary>
internal sealed class HttpRlsContextProvider(IHttpContextAccessor accessor, ICallerSnapshotReader snapshotReader)
    : ICallerContext, IRlsContextProvider
{
    private static readonly string[] FacultyScopedRoles = [AppRoles.FacultySecretariat, AppRoles.DeanOffice];

    private CallerSnapshot? _snapshot;
    private RlsContext? _context;

    public Guid UserId
    {
        get
        {
            var subject = accessor.HttpContext?.User.FindFirstValue("sub");
            return Guid.TryParse(subject, out var id)
                ? id
                : throw new InvalidOperationException("The request has no authenticated subject.");
        }
    }

    public bool IsAal2 =>
        string.Equals(accessor.HttpContext?.User.FindFirstValue("aal"), "aal2", StringComparison.Ordinal);

    public string? TokenEmail => accessor.HttpContext?.User.FindFirstValue("email");

    public RlsContext Current => _context
        ?? throw new InvalidOperationException("The request context has not been resolved; call GetRlsContextAsync first.");

    public async ValueTask<CallerSnapshot> GetSnapshotAsync(CancellationToken ct) =>
        _snapshot ??= await snapshotReader.ReadAsync(UserId, ct);

    public async Task<RlsContext> GetRlsContextAsync(CancellationToken ct)
    {
        if (_context is not null)
        {
            return _context;
        }

        var snapshot = await GetSnapshotAsync(ct);
        var effective = EffectiveRoles(snapshot);
        _context = new RlsContext(
            snapshot.UserId,
            FacultyIds: effective
                .Where(r => r.FacultyId is not null && FacultyScopedRoles.Contains(r.Role, StringComparer.Ordinal))
                .Select(r => r.FacultyId!.Value)
                .Distinct()
                .ToArray(),
            Roles: effective.Select(r => r.Role).Distinct(StringComparer.Ordinal).ToArray(),
            Kind: "api",
            Channel: "api",
            ActorKind: "user",
            ContextRef: Guid.CreateVersion7());
        return _context;
    }

    public async Task<bool> IsInAnyRoleAsync(IReadOnlyCollection<string> roles, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(roles);
        var snapshot = await GetSnapshotAsync(ct);
        return EffectiveRoles(snapshot).Any(r => roles.Contains(r.Role, StringComparer.Ordinal));
    }

    public async ValueTask<bool> HasRoleAsync(string role, Guid? facultyId, CancellationToken ct)
    {
        var snapshot = await GetSnapshotAsync(ct);
        // Only an institution-wide role holds in every faculty; a teacher or student grant without a faculty is scoped to
        // none, never to all.
        return EffectiveRoles(snapshot).Any(r =>
            string.Equals(r.Role, role, StringComparison.Ordinal)
            && (facultyId is null
                || r.FacultyId == facultyId
                || (r.FacultyId is null && AppRoles.ElevatedByMfa.Contains(r.Role, StringComparer.Ordinal))));
    }

    public async ValueTask<IReadOnlyList<Guid>> FacultyIdsForAsync(string role, CancellationToken ct)
    {
        var snapshot = await GetSnapshotAsync(ct);
        return EffectiveRoles(snapshot)
            .Where(r => r.FacultyId is not null && string.Equals(r.Role, role, StringComparison.Ordinal))
            .Select(r => r.FacultyId!.Value)
            .Distinct()
            .ToArray();
    }

    public async ValueTask<bool> IsStudentWithoutGroupAsync(CancellationToken ct)
    {
        var snapshot = await GetSnapshotAsync(ct);
        return snapshot.State == CallerState.Active
            && snapshot.Roles.Any(r => string.Equals(r.Role, AppRoles.Student, StringComparison.Ordinal))
            && snapshot.StudentGroupIds.Count == 0;
    }

    public async ValueTask<bool> HasRawRoleAsync(string role, CancellationToken ct)
    {
        var snapshot = await GetSnapshotAsync(ct);
        return snapshot.State == CallerState.Active
            && snapshot.Roles.Any(r => string.Equals(r.Role, role, StringComparison.Ordinal));
    }

    // No role unless the account is active; the elevated roles count only in a second-factor session. A missing aal
    // claim is aal1.
    private ScopedRole[] EffectiveRoles(CallerSnapshot snapshot)
    {
        if (snapshot.State != CallerState.Active)
        {
            return [];
        }

        var aal2 = IsAal2;
        return snapshot.Roles
            .Where(r => aal2 || !AppRoles.ElevatedByMfa.Contains(r.Role, StringComparer.Ordinal))
            .ToArray();
    }
}
