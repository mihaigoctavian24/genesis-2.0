using System.Security.Claims;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Identity.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Identity.Application;

/// <summary>
/// Reads the caller snapshot: the cache first, then the database in a read-only system scope (no user is the actor yet, so
/// the lookup is not audited as the caller's work). A subject without an account is provisioned on this first request
/// when the institution's rules allow it (<see cref="IdentityProvisioning"/>) and the snapshot is read again after that
/// commit; otherwise it is reported as not provisioned and is never cached.
/// </summary>
internal sealed partial class CallerSnapshotReader(
    IUnitOfWork unitOfWork,
    ICallerSnapshotCache cache,
    IdentityProvisioning provisioning,
    IHttpContextAccessor accessor,
    ILogger<CallerSnapshotReader> logger) : ICallerSnapshotReader
{
    public async ValueTask<CallerSnapshot> ReadAsync(Guid userId, CancellationToken ct)
    {
        // The version is read before the database, so a change committed after this point makes the write below a no-op.
        var cached = await cache.GetAsync(userId, ct);
        if (cached.Snapshot is { } hit)
        {
            return hit;
        }

        var snapshot = await LoadAsync(userId, ct);
        if (snapshot.State == CallerState.NotProvisioned && await TryProvisionAsync(userId, ct))
        {
            // Provisioning invalidated the entry, so the version read above is stale and the fresh snapshot is not cached
            // by this request; the next one caches it.
            snapshot = await LoadAsync(userId, ct);
            if (snapshot.State == CallerState.NotProvisioned)
            {
                // Provisioning hit the unique address of another account (re-created at the provider with a new subject):
                // only an administrator can resolve it, so it is said once per request, without the address.
                LogAddressTaken();
            }
        }

        if (snapshot.State != CallerState.NotProvisioned)
        {
            await cache.SetAsync(snapshot, cached.Version, ct);
        }

        return snapshot;
    }

    // Only the request's own principal can create its account: the subject must be the token's subject.
    private async Task<bool> TryProvisionAsync(Guid userId, CancellationToken ct)
    {
        var principal = accessor.HttpContext?.User;
        if (!Guid.TryParse(principal?.FindFirstValue("sub"), out var subject) || subject != userId)
        {
            return false;
        }

        return await provisioning.ProvisionAsync(userId, CallerClaims.From(principal), ct);
    }

    private async Task<CallerSnapshot> LoadAsync(Guid userId, CancellationToken ct)
    {
        var context = RlsContext.Empty with
        {
            Kind = "system_job",
            Channel = "system",
            ActorKind = "system",
            ContextRef = userId,
        };

        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await using var db = scope.CreateDbContext<IdentityDbContext>();

        var user = await db.AppUsers.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Email, u.Status })
            .SingleOrDefaultAsync(ct);
        if (user is null)
        {
            return CallerSnapshot.NotProvisioned(userId);
        }

        var roles = await db.RoleAssignments.AsNoTracking()
            .Where(r => r.UserId == userId)
            .OrderBy(r => r.Role)
            .ThenBy(r => r.FacultyId)
            .ThenBy(r => r.ProgramId)
            .Select(r => new ScopedRole(r.Role, r.FacultyId, r.ProgramId))
            .ToListAsync(ct);
        var groups = await db.StudentMemberships.AsNoTracking()
            .Where(m => m.UserId == userId)
            .OrderBy(m => m.StudentGroupId)
            .Select(m => m.StudentGroupId)
            .ToListAsync(ct);

        var teacherId = await db.TeacherRefs.AsNoTracking()
            .Where(t => t.UserId == userId)
            .Select(t => (Guid?)t.Id)
            .FirstOrDefaultAsync(ct);

        return new CallerSnapshot(userId, ParseState(user.Status), user.Email, roles, groups, teacherId);
    }

    // An unknown status is the most restrictive known state; the database CHECK makes this unreachable.
    private static CallerState ParseState(string status) => status switch
    {
        "active" => CallerState.Active,
        "suspended" => CallerState.Suspended,
        _ => CallerState.Deactivated,
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "A subject could not be provisioned because its e-mail address belongs to another account.")]
    private partial void LogAddressTaken();
}
