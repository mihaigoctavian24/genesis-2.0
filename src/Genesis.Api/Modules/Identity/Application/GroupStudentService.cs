using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Identity.Persistence;
using Genesis.Api.Modules.Identity.Public;
using Genesis.Contracts.Identity;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Identity.Application;

/// <summary>
/// The students of a student group, managed by hand (D-12). The group's faculty decides who may look and who may change:
/// the secretariat and dean office of that faculty read, its secretariat writes, the general secretariat reads every
/// group and the administrator reads and writes every group. A caller outside that scope gets 404, as if the group did
/// not exist.
/// </summary>
internal sealed class GroupStudentService(
    IUnitOfWork unitOfWork,
    ICallerContext caller,
    IFacultyScopeAuthorizer facultyScope,
    IStudentMembershipLinker linker,
    AccessChangeBus accessChanges,
    MembershipAuditor auditor)
{
    private const int MaxEmailLength = 254;

    private static readonly string[] GlobalWriters = [AppRoles.Admin];

    public async Task<IdentityResult<GroupStudentsDto>> ListAsync(Guid groupId, CancellationToken ct)
    {
        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await using var db = scope.CreateDbContext<IdentityDbContext>();

        if (await AuthorizeAsync(db, groupId, write: false, ct) is { } refused)
        {
            return IdentityResult<GroupStudentsDto>.Failed(refused);
        }

        var members = await (
            from m in db.StudentMemberships.AsNoTracking()
            join u in db.AppUsers.AsNoTracking() on m.UserId equals u.Id
            where m.StudentGroupId == groupId
            orderby u.DisplayName, u.Email
            select new GroupMemberDto(u.Id, u.Email, u.DisplayName)).ToListAsync(ct);
        var pending = await db.PendingStudentMemberships.AsNoTracking()
            .Where(p => p.StudentGroupId == groupId)
            .OrderBy(p => p.Email)
            .Select(p => p.Email)
            .ToListAsync(ct);
        return IdentityResult<GroupStudentsDto>.Success(new GroupStudentsDto(members, pending));
    }

    public async Task<IdentityResult<GroupStudentAddResult>> AddAsync(Guid groupId, GroupStudentAdd request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var email = EmailDomains.Normalize(request.Email ?? string.Empty);
        if (email.Length > MaxEmailLength || !EmailDomains.IsWellFormed(email))
        {
            return IdentityResult<GroupStudentAddResult>.Invalid(new Dictionary<string, string[]> { ["email"] = ["Give a valid e-mail address."] });
        }

        // Two secretaries adding the same student at once: the loser's insert hits the key, and a second attempt finds the row.
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await AddOnceAsync(groupId, email, ct);
            }
            catch (Exception exception) when (attempt == 0 && exception is not OperationCanceledException && IdentityErrors.IsUniqueViolation(exception))
            {
            }
            catch (Exception exception) when (exception is not OperationCanceledException && IdentityErrors.Translate<GroupStudentAddResult>(exception) is { } failure)
            {
                return failure;
            }
        }
    }

    public async Task<IdentityResult<bool>> RemoveMemberAsync(Guid groupId, Guid userId, CancellationToken ct)
    {
        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await using var db = scope.CreateDbContext<IdentityDbContext>();

        if (await AuthorizeAsync(db, groupId, write: true, ct) is { } refused)
        {
            return IdentityResult<bool>.Failed(refused);
        }

        var membership = await db.StudentMemberships.SingleOrDefaultAsync(m => m.UserId == userId && m.StudentGroupId == groupId, ct);
        if (membership is null)
        {
            return NotFound<bool>();
        }

        db.StudentMemberships.Remove(membership);
        await db.SaveChangesAsync(ct);
        await auditor.MembershipRemovedAsync(scope, db, userId, groupId, "group_unlink", ct);
        accessChanges.Invalidate(scope, userId);
        await scope.CommitAsync(ct);
        return IdentityResult<bool>.Success(true);
    }

    public async Task<IdentityResult<bool>> RemovePendingAsync(Guid groupId, string? email, CancellationToken ct)
    {
        var address = EmailDomains.Normalize(email ?? string.Empty);
        if (address.Length == 0)
        {
            return IdentityResult<bool>.Invalid(new Dictionary<string, string[]> { ["email"] = ["Give the pending e-mail address."] });
        }

        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await using var db = scope.CreateDbContext<IdentityDbContext>();

        if (await AuthorizeAsync(db, groupId, write: true, ct) is { } refused)
        {
            return IdentityResult<bool>.Failed(refused);
        }

        var pending = await db.PendingStudentMemberships.SingleOrDefaultAsync(p => p.Email == address && p.StudentGroupId == groupId, ct);
        if (pending is null)
        {
            return NotFound<bool>();
        }

        db.PendingStudentMemberships.Remove(pending);
        await db.SaveChangesAsync(ct);
        await auditor.PendingRemovedAsync(scope, db, groupId, "group_unlink", ct);
        await scope.CommitAsync(ct);
        return IdentityResult<bool>.Success(true);
    }

    private async Task<IdentityResult<GroupStudentAddResult>> AddOnceAsync(Guid groupId, string email, CancellationToken ct)
    {
        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await using var db = scope.CreateDbContext<IdentityDbContext>();

        if (await AuthorizeAsync(db, groupId, write: true, ct) is { } refused)
        {
            return IdentityResult<GroupStudentAddResult>.Failed(refused);
        }

        var outcome = await linker.LinkByEmailAsync(scope, groupId, email, ct);
        if (outcome == LinkOutcome.NotStudent)
        {
            return IdentityResult<GroupStudentAddResult>.Failed(
                StatusCodes.Status422UnprocessableEntity,
                ErrorCodes.IdentityInvitationDomainNotAllowed,
                "Only student addresses of the institution can be added to a group.");
        }

        await scope.CommitAsync(ct);
        return IdentityResult<GroupStudentAddResult>.Success(new GroupStudentAddResult(Name(outcome)));
    }

    // The group's faculty is read through the keyless reference; a group the caller may not touch is reported as missing.
    private async Task<IdentityFailure?> AuthorizeAsync(IdentityDbContext db, Guid groupId, bool write, CancellationToken ct)
    {
        var group = await db.StudentGroups.AsNoTracking().Where(g => g.Id == groupId).Select(g => new { g.FacultyId }).FirstOrDefaultAsync(ct);
        if (group is null || !await facultyScope.CanReadAsync(group.FacultyId, ct))
        {
            return NotFound<bool>().Failure;
        }

        if (write && !await facultyScope.CanManageAsync(group.FacultyId, ct) && !await caller.IsInAnyRoleAsync(GlobalWriters, ct))
        {
            return new IdentityFailure(StatusCodes.Status403Forbidden, ErrorCodes.Forbidden, "You may not change the students of this group.");
        }

        return null;
    }

    private static IdentityResult<T> NotFound<T>() =>
        IdentityResult<T>.Failed(StatusCodes.Status404NotFound, ErrorCodes.NotFound, UndisclosedResource.Detail);

    private static string Name(LinkOutcome outcome) => outcome switch
    {
        LinkOutcome.Linked => "linked",
        LinkOutcome.Pending => "pending",
        LinkOutcome.AlreadyLinked => "already_linked",
        LinkOutcome.AlreadyPending => "already_pending",
        _ => throw new ArgumentOutOfRangeException(nameof(outcome)),
    };
}
