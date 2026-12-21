using System.Text.Json;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Identity.Domain;
using Genesis.Api.Modules.Identity.Persistence;
using Genesis.Contracts.Identity;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Identity.Application;

/// <summary>
/// Creates the application account of a subject on its first authenticated request: a student from a student domain, or
/// staff with a pending invitation for the exact address. Everything happens in one transaction, including the
/// conversion of pending group links and the other modules' parts (the teacher link), so an account exists completely
/// or not at all.
/// </summary>
internal sealed partial class IdentityProvisioning(
    IUnitOfWork unitOfWork,
    IEnumerable<IUserProvisioningParticipant> participants,
    AccessChangeBus accessChanges,
    MembershipAuditor auditor,
    TimeProvider clock,
    ILogger<IdentityProvisioning> logger)
{
    private const int MaxDisplayNameLength = 120;
    private const string FirstSignIn = "first_sign_in";
    private const string ForeignKeyViolation = "23503";
    private const string CheckViolation = "23514";
    private const string NotNullViolation = "23502";

    private static readonly JsonSerializerOptions GrantOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Provisions the account of <paramref name="subject"/> when the institution's rules allow it.
    /// </summary>
    /// <returns>
    /// True when an account for the subject exists afterwards, whether this call created it or a simultaneous request did;
    /// false when the subject may not have an account, in which case nothing was written.
    /// </returns>
    public async Task<bool> ProvisionAsync(Guid subject, CallerClaims claims, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(claims);

        // The e-mail claim is the only input from the token; the provider confirms the address before it signs a token.
        if (claims.MetadataSaysUnverified || string.IsNullOrWhiteSpace(claims.Email))
        {
            return false;
        }

        var email = EmailDomains.Normalize(claims.Email);
        var domain = EmailDomains.DomainOf(email);
        var localPart = EmailDomains.LocalPartOf(email);
        if (domain is null || localPart is null)
        {
            return false;
        }

        // The change is made by the system on behalf of nobody; the subject is the reference that ties its audit rows together.
        var context = RlsContext.Empty with
        {
            Kind = "system_job",
            Channel = "system",
            ActorKind = "system",
            ContextRef = subject,
        };

        try
        {
            await using var scope = await unitOfWork.BeginAsync(context, ct);
            await using var db = scope.CreateDbContext<IdentityDbContext>();

            var institution = await db.Institutions.AsNoTracking().FirstOrDefaultAsync(ct);
            if (institution is null || !EmailDomains.IsAllowed(domain, institution))
            {
                return false;
            }

            var displayName = localPart.Length > MaxDisplayNameLength ? localPart[..MaxDisplayNameLength] : localPart;
            var isStudent = EmailDomains.IsStudent(domain, institution);

            // Serialised with a secretariat linking the same address to a group (see StudentMembershipLinker) and with a
            // simultaneous first request of the same subject, which finds the account the winner committed.
            await IdentityLock.AcquireAddressAsync(scope, email, ct);
            if (await db.AppUsers.AsNoTracking().AnyAsync(u => u.Id == subject, ct))
            {
                return true;
            }
            var provisioned = isStudent
                ? await ProvisionStudentAsync(scope, db, subject, email, displayName, ct)
                : await ProvisionStaffAsync(db, subject, email, displayName, ct);
            if (!provisioned)
            {
                return false;
            }

            var user = new ProvisionedUser(subject, email, isStudent);
            foreach (var participant in participants)
            {
                await participant.OnUserProvisionedAsync(scope, user, ct);
            }

            accessChanges.Invalidate(scope, subject);
            await scope.CommitAsync(ct);
            LogProvisioned(isStudent ? "student" : "staff");
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException && IdentityErrors.IsUniqueViolation(exception))
        {
            // A simultaneous first request created the account (or the address belongs to another account); the caller re-reads.
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException && RefusalOf(exception) is { } refusal)
        {
            // The database refused the account (an invitation revoked meanwhile, a scope deleted, a malformed grant): the
            // subject is reported as not provisioned, the documented 403, instead of a 500 on every request.
            LogProvisioningRefused(refusal);
            return false;
        }
    }

    // The SQLSTATE (or the concurrency conflict) behind a refusal that leaves the subject without an account; null otherwise.
    private static string? RefusalOf(Exception exception)
    {
        if (exception is DbUpdateConcurrencyException)
        {
            return "concurrency";
        }

        return PostgresErrors.Unwrap(exception)?.SqlState is { } state && state is ForeignKeyViolation or CheckViolation or NotNullViolation
            ? state
            : null;
    }

    private async Task<bool> ProvisionStudentAsync(IUnitOfWorkScope scope, IdentityDbContext db, Guid subject, string email, string displayName, CancellationToken ct)
    {
        db.AppUsers.Add(new AppUser(subject, email, displayName));
        await db.SaveChangesAsync(ct);

        db.RoleAssignments.Add(new RoleAssignment(subject, AppRoles.Student));
        var pending = await db.PendingStudentMemberships.Where(p => p.Email == email).ToListAsync(ct);
        foreach (var link in pending)
        {
            db.StudentMemberships.Add(new StudentMembership(subject, link.StudentGroupId));
            db.PendingStudentMemberships.Remove(link);
        }

        await db.SaveChangesAsync(ct);
        foreach (var link in pending)
        {
            await auditor.MembershipAddedAsync(scope, db, subject, link.StudentGroupId, FirstSignIn, ct);
            await auditor.PendingRemovedAsync(scope, db, link.StudentGroupId, FirstSignIn, ct);
        }

        return true;
    }

    private async Task<bool> ProvisionStaffAsync(IdentityDbContext db, Guid subject, string email, string displayName, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var invitation = await db.UserInvitations
            .Where(i => i.Email == email && i.Status == "pending" && i.ExpiresAt > now)
            .SingleOrDefaultAsync(ct);
        if (invitation is null)
        {
            return false;
        }

        var parsed = ParseGrants(invitation.Grants);
        var grants = await StillValidAsync(db, invitation.InvitedBy, parsed, ct);
        if (grants.Count < parsed.Count)
        {
            LogGrantsDropped(parsed.Count - grants.Count);
        }

        if (grants.Count == 0)
        {
            LogInvitationWithoutValidGrants();
            return false;
        }

        db.AppUsers.Add(new AppUser(subject, email, displayName) { InvitationId = invitation.Id });
        await db.SaveChangesAsync(ct);

        foreach (var grant in grants)
        {
            db.RoleAssignments.Add(new RoleAssignment(subject, grant.Role!, grant.FacultyId, grant.ProgramId, invitation.InvitedBy));
        }

        invitation.Status = "accepted";
        invitation.AcceptedUserId = subject;
        invitation.AcceptedAt = now;
        await db.SaveChangesAsync(ct);
        return true;
    }

    // An invitation is honoured as its inviter could grant it today, not as it was created: a grant the inviter may no longer
    // give (demoted, suspended, deactivated) or whose faculty or program is gone is dropped. Invitations written by the
    // migrator have no inviter and are checked for their shape and scope only.
    private static async Task<List<Grant>> StillValidAsync(IdentityDbContext db, Guid? invitedBy, List<Grant> grants, CancellationToken ct)
    {
        var validation = new GrantValidation(db);
        var valid = new List<Grant>(grants.Count);
        IReadOnlyCollection<string>? inviterRoles = null;
        IReadOnlyCollection<Guid> inviterFaculties = [];
        if (invitedBy is { } inviter)
        {
            var active = await db.AppUsers.AsNoTracking().AnyAsync(u => u.Id == inviter && u.Status == "active", ct);
            var roles = active
                ? await db.RoleAssignments.AsNoTracking().Where(r => r.UserId == inviter).Select(r => new { r.Role, r.FacultyId }).ToListAsync(ct)
                : [];
            inviterRoles = [.. roles.Select(r => r.Role).Distinct(StringComparer.Ordinal)];
            inviterFaculties = [.. roles.Where(r => r.Role == AppRoles.FacultySecretariat && r.FacultyId is not null).Select(r => r.FacultyId!.Value)];
        }

        foreach (var grant in grants)
        {
            var dto = new RoleGrantDto(grant.Role!, grant.FacultyId, grant.ProgramId);
            if (await validation.ValidateAsync(dto, ct) is not null)
            {
                continue;
            }

            if (inviterRoles is not null && RoleAssignability.Check(inviterRoles, inviterFaculties, dto) is not null)
            {
                continue;
            }

            valid.Add(grant);
        }

        return valid;
    }

    // Permissive on purpose: the migrator writes {"role":"admin"}, invitations write the camel-case form; entries with an
    // unknown role are ignored and repeated grants collapse into one.
    private static List<Grant> ParseGrants(string json)
    {
        List<Grant>? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<List<Grant>>(json, GrantOptions);
        }
        catch (JsonException)
        {
            return [];
        }

        return (parsed ?? [])
            .Where(g => g.Role is not null && AppRoles.All.Contains(g.Role, StringComparer.Ordinal))
            .DistinctBy(g => (g.Role, g.FacultyId, g.ProgramId))
            .ToList();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Provisioned a {Kind} account.")]
    private partial void LogProvisioned(string kind);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A pending invitation has no usable grants; no account was created.")]
    private partial void LogInvitationWithoutValidGrants();

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Count} grant(s) of an invitation were dropped at acceptance: the inviter may no longer grant them or their scope is gone.")]
    private partial void LogGrantsDropped(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The database refused to provision an account ({Refusal}); the subject stays not provisioned.")]
    private partial void LogProvisioningRefused(string refusal);

    private sealed record Grant(string? Role, Guid? FacultyId, Guid? ProgramId);
}
