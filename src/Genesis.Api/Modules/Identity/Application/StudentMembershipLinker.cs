using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Identity.Domain;
using Genesis.Api.Modules.Identity.Persistence;
using Genesis.Api.Modules.Identity.Public;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Identity.Application;

/// <summary>
/// <see cref="IStudentMembershipLinker"/> over the caller's scope. A student with an account is linked at once and their
/// cached snapshot is dropped after the commit, so <c>student_without_group</c> ends on their next request.
/// </summary>
internal sealed class StudentMembershipLinker(AccessChangeBus accessChanges, MembershipAuditor auditor) : IStudentMembershipLinker
{
    private const string Source = "group_link";

    public async Task<LinkOutcome> LinkByEmailAsync(IUnitOfWorkScope scope, Guid groupId, string email, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(email);

        var address = EmailDomains.Normalize(email);
        await using var db = scope.CreateDbContext<IdentityDbContext>();

        // Serialised with the student's first sign-in: either the account is committed and is linked here, or the pending
        // link is committed before provisioning reads it, never an orphan pending row next to a new account.
        await IdentityLock.AcquireAddressAsync(scope, address, ct);

        var institution = await db.Institutions.AsNoTracking().FirstOrDefaultAsync(ct);
        if (institution is null || !EmailDomains.IsStudent(EmailDomains.DomainOf(address), institution))
        {
            return LinkOutcome.NotStudent;
        }

        var account = await db.AppUsers.AsNoTracking()
            .Where(u => u.Email == address)
            .Select(u => new { u.Id, IsStudent = db.RoleAssignments.Any(r => r.UserId == u.Id && r.Role == AppRoles.Student) })
            .FirstOrDefaultAsync(ct);

        if (account is null)
        {
            if (await db.PendingStudentMemberships.AnyAsync(p => p.Email == address && p.StudentGroupId == groupId, ct))
            {
                return LinkOutcome.AlreadyPending;
            }

            db.PendingStudentMemberships.Add(new PendingStudentMembership(address, groupId, scope.Context.UserId));
            await db.SaveChangesAsync(ct);
            await auditor.PendingAddedAsync(scope, db, groupId, Source, ct);
            return LinkOutcome.Pending;
        }

        if (!account.IsStudent)
        {
            return LinkOutcome.NotStudent;
        }

        if (await db.StudentMemberships.AnyAsync(m => m.UserId == account.Id && m.StudentGroupId == groupId, ct))
        {
            return LinkOutcome.AlreadyLinked;
        }

        db.StudentMemberships.Add(new StudentMembership(account.Id, groupId, scope.Context.UserId));

        // A pending link of the same address in this group is superseded by the membership.
        var leftover = await db.PendingStudentMemberships.Where(p => p.Email == address && p.StudentGroupId == groupId).ToListAsync(ct);
        db.PendingStudentMemberships.RemoveRange(leftover);
        await db.SaveChangesAsync(ct);
        await auditor.MembershipAddedAsync(scope, db, account.Id, groupId, Source, ct);
        if (leftover.Count > 0)
        {
            await auditor.PendingRemovedAsync(scope, db, groupId, Source, ct);
        }

        accessChanges.Invalidate(scope, account.Id);
        return LinkOutcome.Linked;
    }
}
