using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Identity.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Identity.Application;

/// <summary>
/// Records the changes of student-group membership. A membership has a composite key and a pending link is keyed by an
/// address, so the entity audit cannot identify them; each change is a semantic event on the caller's scope instead. The
/// student's id identifies a membership, the group's id a pending link, and no e-mail address is written.
/// </summary>
internal sealed class MembershipAuditor(IAccessAuditSink sink)
{
    public const string MembershipEntity = "student_membership";
    public const string PendingEntity = "pending_student_membership";

    public Task MembershipAddedAsync(IUnitOfWorkScope scope, IdentityDbContext db, Guid userId, Guid groupId, string source, CancellationToken ct) =>
        RecordAsync(scope, db, "create", MembershipEntity, userId, groupId, source, ct);

    public Task MembershipRemovedAsync(IUnitOfWorkScope scope, IdentityDbContext db, Guid userId, Guid groupId, string source, CancellationToken ct) =>
        RecordAsync(scope, db, "delete", MembershipEntity, userId, groupId, source, ct);

    public Task PendingAddedAsync(IUnitOfWorkScope scope, IdentityDbContext db, Guid groupId, string source, CancellationToken ct) =>
        RecordAsync(scope, db, "create", PendingEntity, groupId, groupId, source, ct);

    public Task PendingRemovedAsync(IUnitOfWorkScope scope, IdentityDbContext db, Guid groupId, string source, CancellationToken ct) =>
        RecordAsync(scope, db, "delete", PendingEntity, groupId, groupId, source, ct);

    private async Task RecordAsync(
        IUnitOfWorkScope scope,
        IdentityDbContext db,
        string action,
        string entity,
        Guid entityId,
        Guid groupId,
        string source,
        CancellationToken ct)
    {
        var faculty = await db.StudentGroups.AsNoTracking().Where(g => g.Id == groupId).Select(g => (Guid?)g.FacultyId).FirstOrDefaultAsync(ct);
        var details = new Dictionary<string, string> { ["studentGroupId"] = groupId.ToString(), ["source"] = source };
        await sink.RecordAsync(scope, new AccessAuditEvent(action, entity, entityId, faculty, details), ct);
    }
}
