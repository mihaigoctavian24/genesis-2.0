using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Identity.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Identity.Application;

/// <summary>
/// Reads the caller snapshot: the cache first, then the database in a read-only system scope (no user is the actor yet, so
/// the lookup is not audited as the caller's work). A subject without an account is reported as not provisioned and is
/// never cached, so provisioning takes effect on the next request.
/// </summary>
internal sealed class CallerSnapshotReader(IUnitOfWork unitOfWork, ICallerSnapshotCache cache) : ICallerSnapshotReader
{
    public async ValueTask<CallerSnapshot> ReadAsync(Guid userId, CancellationToken ct)
    {
        var cached = await cache.GetAsync(userId, ct);
        if (cached is not null)
        {
            return cached;
        }

        var snapshot = await LoadAsync(userId, ct);
        if (snapshot.State != CallerState.NotProvisioned)
        {
            await cache.SetAsync(snapshot, ct);
        }

        return snapshot;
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

        return new CallerSnapshot(userId, ParseState(user.Status), user.Email, roles, groups, TeacherId: null);
    }

    // An unknown status is the most restrictive known state; the database CHECK makes this unreachable.
    private static CallerState ParseState(string status) => status switch
    {
        "active" => CallerState.Active,
        "suspended" => CallerState.Suspended,
        _ => CallerState.Deactivated,
    };
}
