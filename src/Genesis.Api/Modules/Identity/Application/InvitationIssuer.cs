using System.Text.Json;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Identity.Domain;
using Genesis.Api.Modules.Identity.Persistence;
using Genesis.Api.Modules.Identity.Public;
using Genesis.Contracts.Identity;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Identity.Application;

/// <summary>
/// <see cref="IInvitationIssuer"/> over the caller's scope. The validation of a row is the one <c>POST /users/invitations</c>
/// always applied; moving it here lets the import apply it row by row in its own transaction.
/// </summary>
internal sealed class InvitationIssuer(ICallerContext caller, TimeProvider clock) : IInvitationIssuer
{
    /// <summary>How long a pending invitation stays usable.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(14);

    private const string NotCreated = "not_created";
    private const int MaxEmailLength = 254;

    private static readonly JsonSerializerOptions GrantOptions = new(JsonSerializerDefaults.Web);

    public async Task<InvitationOutcome?> InviteAsync(IUnitOfWorkScope scope, InvitationRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Rows);

        // The whole check is made for one actor, the one the scope was opened for: the roles and the user come from the scope, and
        // the faculty-secretariat grants (which the scope's faculty list mixes with the dean-office ones) are read for the same
        // user, so a scope opened under another identity cannot be combined with the HTTP caller's grants.
        if (scope.Context.UserId is not { } actor || actor != caller.UserId)
        {
            throw new InvalidOperationException("An invitation is issued in a unit of work opened for the calling user.");
        }

        var now = clock.GetUtcNow();
        var secretariatFaculties = await caller.FacultyIdsForAsync(AppRoles.FacultySecretariat, ct);
        await using var db = scope.CreateDbContext<IdentityDbContext>();

        var institution = await db.Institutions.AsNoTracking().FirstOrDefaultAsync(ct);
        if (institution is null)
        {
            return null;
        }

        var validation = new GrantValidation(db);
        var invitedInThisRequest = new HashSet<string>(StringComparer.Ordinal);
        var results = new List<InvitationRowResult>(request.Rows.Count);
        for (var index = 0; index < request.Rows.Count; index++)
        {
            results.Add(await InviteRowAsync(index, request.Rows[index], actor, scope.Context.Roles, secretariatFaculties, institution, validation, db, invitedInThisRequest, now, ct));
        }

        await db.SaveChangesAsync(ct);
        return new InvitationOutcome(institution.DefaultLanguage, results);
    }

    public async Task<AddressAccess?> FindByEmailAsync(IUnitOfWorkScope scope, string email, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(email);

        if (!RoleAssignability.SeesAll(scope.Context.Roles))
        {
            return null;
        }

        var address = EmailDomains.Normalize(email);
        var now = clock.GetUtcNow();
        await using var db = scope.CreateDbContext<IdentityDbContext>();

        var account = await db.AppUsers.AsNoTracking().Where(u => u.Email == address).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(ct);
        var roles = account is { } id
            ? await db.RoleAssignments.AsNoTracking().Where(r => r.UserId == id).Select(r => new RoleGrantDto(r.Role, r.FacultyId, r.ProgramId)).ToListAsync(ct)
            : [];
        var pending = await db.UserInvitations.AsNoTracking()
            .Where(i => i.Email == address && i.Status == "pending" && i.ExpiresAt > now)
            .Select(i => new { i.Id, i.Grants })
            .FirstOrDefaultAsync(ct);
        return new AddressAccess(account, roles, pending?.Id, pending is null ? [] : ParseGrants(pending.Grants) ?? []);
    }

    /// <summary>The grants stored with an invitation; null when they are not a JSON list. Entries without a role are dropped.</summary>
    public static List<RoleGrantDto>? ParseGrants(string json)
    {
        try
        {
            return [.. (JsonSerializer.Deserialize<List<RoleGrantDto>>(json, GrantOptions) ?? []).Where(g => g?.Role is not null)];
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static InvitationRowResult Refused(int index, string email, string code) => new(index, email, "refused", null, code);

    private static async Task<InvitationRowResult> InviteRowAsync(
        int index,
        InvitationRow? row,
        Guid actor,
        IReadOnlyCollection<string> callerRoles,
        IReadOnlyCollection<Guid> secretariatFaculties,
        Institution institution,
        GrantValidation validation,
        IdentityDbContext db,
        HashSet<string> invitedInThisRequest,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var email = EmailDomains.Normalize(row?.Email ?? string.Empty);
        var domain = EmailDomains.DomainOf(email);
        if (row is null || email.Length > MaxEmailLength || !EmailDomains.IsWellFormed(email) || domain is null)
        {
            return Refused(index, email, ErrorCodes.ValidationFailed);
        }

        if (!EmailDomains.IsAllowed(domain, institution) || EmailDomains.IsStudent(domain, institution))
        {
            return Refused(index, email, ErrorCodes.IdentityInvitationDomainNotAllowed);
        }

        var grant = new RoleGrantDto(row.Role, row.FacultyId, row.ProgramId);
        if (await validation.ValidateAsync(grant, ct) is not null)
        {
            return Refused(index, email, ErrorCodes.ValidationFailed);
        }

        if (RoleAssignability.Check(callerRoles, secretariatFaculties, grant) is not null)
        {
            return Refused(index, email, ErrorCodes.IdentityUserRoleNotAssignable);
        }

        // Only after the caller is known to be allowed to invite this role is the state of the address revealed, and to a
        // faculty secretariat only as far as its own faculties and its own invitations go: an account elsewhere or another
        // sender's invitation is reported as the neutral not_created.
        var seesAll = RoleAssignability.SeesAll(callerRoles);
        var account = await db.AppUsers.AsNoTracking().Where(u => u.Email == email).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(ct);
        if (account is { } existing)
        {
            var inScope = seesAll || await db.RoleAssignments.AsNoTracking()
                .AnyAsync(r => r.UserId == existing && r.FacultyId != null && secretariatFaculties.Contains(r.FacultyId.Value), ct);
            return new InvitationRowResult(index, email, inScope ? "already_user" : NotCreated, null, null);
        }

        if (invitedInThisRequest.Contains(email))
        {
            return new InvitationRowResult(index, email, "already_invited", null, null);
        }

        // An invitation that ran out must not block a new one, so it is closed inside this transaction first.
        var lapsed = await db.UserInvitations.Where(i => i.Email == email && i.Status == "pending" && i.ExpiresAt <= now).ToListAsync(ct);
        if (lapsed.Count > 0)
        {
            foreach (var invitation in lapsed)
            {
                invitation.Status = "expired";
            }

            await db.SaveChangesAsync(ct);
        }

        var pendingFrom = await db.UserInvitations.AsNoTracking()
            .Where(i => i.Email == email && i.Status == "pending")
            .Select(i => new { i.InvitedBy })
            .FirstOrDefaultAsync(ct);
        if (pendingFrom is not null)
        {
            var own = seesAll || pendingFrom.InvitedBy == actor;
            return new InvitationRowResult(index, email, own ? "already_invited" : NotCreated, null, null);
        }

        var created = new UserInvitation(email, JsonSerializer.Serialize(new[] { grant }, GrantOptions), actor, now + Lifetime);
        db.UserInvitations.Add(created);
        invitedInThisRequest.Add(email);
        return new InvitationRowResult(index, email, "created", created.Id, null);
    }
}
