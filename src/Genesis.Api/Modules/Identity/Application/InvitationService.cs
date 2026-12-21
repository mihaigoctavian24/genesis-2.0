using System.Text.Json;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Identity.Domain;
using Genesis.Api.Modules.Identity.Persistence;
using Genesis.Contracts;
using Genesis.Contracts.Identity;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Identity.Application;

/// <summary>Staff invitations: creating them in bulk under the assignability rules, listing and revoking them (D-13).</summary>
internal sealed class InvitationService(IUnitOfWork unitOfWork, ICallerContext caller, TimeProvider clock, IConfiguration configuration)
{
    /// <summary>Most rows one request may carry.</summary>
    public const int MaxRows = 500;

    /// <summary>How long a pending invitation stays usable.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(14);

    private const string DefaultWebBaseUrl = "http://localhost:3000";
    private const string NotCreated = "not_created";
    private const int MaxEmailLength = 254;

    private static readonly string[] Statuses = ["pending", "accepted", "expired", "revoked"];
    private static readonly JsonSerializerOptions GrantOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Creates the invitations of every acceptable row in one transaction. A row that cannot be invited (wrong domain, a role
    /// the caller may not assign, an address that already has an account or a pending invitation) is reported in the answer
    /// and does not fail the others. No e-mail is sent: the caller hands the sign-in address to the invited people.
    /// </summary>
    public async Task<IdentityResult<InvitationResultDto>> InviteAsync(InvitationRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Rows is null || request.Rows.Count is 0 or > MaxRows)
        {
            return IdentityResult<InvitationResultDto>.Invalid(new Dictionary<string, string[]>
            {
                ["rows"] = [$"Send between 1 and {MaxRows} rows."],
            });
        }

        var context = await caller.GetRlsContextAsync(ct);
        var secretariatFaculties = await caller.FacultyIdsForAsync(AppRoles.FacultySecretariat, ct);

        // Two requests inviting the same new address race on the unique index of pending invitations; the loser retries once
        // and finds the winner's row, which it reports as already invited.
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await InviteOnceAsync(request.Rows, context, secretariatFaculties, ct);
            }
            catch (Exception exception) when (attempt == 0 && exception is not OperationCanceledException && IdentityErrors.IsUniqueViolation(exception))
            {
            }
            catch (Exception exception) when (exception is not OperationCanceledException && IdentityErrors.Translate<InvitationResultDto>(exception) is { } failure)
            {
                return failure;
            }
        }
    }

    public async Task<IdentityResult<Page<InvitationDto>>> ListAsync(string? status, string? cursor, int? limit, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (status is not null && !Statuses.Contains(status, StringComparer.Ordinal))
        {
            errors["status"] = ["Use pending, accepted, expired or revoked."];
        }

        if (limit is < 1 or > PageCursor.MaxLimit)
        {
            errors["limit"] = [$"Use between 1 and {PageCursor.MaxLimit}."];
        }

        if (errors.Count > 0)
        {
            return IdentityResult<Page<InvitationDto>>.Invalid(errors);
        }

        DateTimeOffset cursorKey = default;
        Guid cursorId = default;
        if (cursor is not null && !PageCursor.TryDecode(cursor, out cursorKey, out cursorId))
        {
            return IdentityResult<Page<InvitationDto>>.Failed(StatusCodes.Status400BadRequest, ErrorCodes.MalformedRequest, "The cursor is not valid.");
        }

        var take = limit ?? PageCursor.DefaultLimit;
        var now = clock.GetUtcNow();
        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await using var db = scope.CreateDbContext<IdentityDbContext>();

        var query = db.UserInvitations.AsNoTracking().AsQueryable();
        if (!SeesAll(context.Roles))
        {
            // A faculty secretariat sees only what it sent.
            var self = caller.UserId;
            query = query.Where(i => i.InvitedBy == self);
        }

        query = status switch
        {
            "pending" => query.Where(i => i.Status == "pending" && i.ExpiresAt > now),
            "expired" => query.Where(i => i.Status == "expired" || (i.Status == "pending" && i.ExpiresAt <= now)),
            not null => query.Where(i => i.Status == status),
            null => query,
        };

        if (cursor is not null)
        {
            query = query.Where(i => i.CreatedAt < cursorKey || (i.CreatedAt == cursorKey && i.Id.CompareTo(cursorId) < 0));
        }

        var rows = await query.OrderByDescending(i => i.CreatedAt).ThenByDescending(i => i.Id).Take(take + 1).ToListAsync(ct);
        var more = rows.Count > take;
        var page = rows.Take(take).ToList();
        var next = more ? PageCursor.Encode(page[^1].CreatedAt, page[^1].Id) : null;
        return IdentityResult<Page<InvitationDto>>.Success(new Page<InvitationDto>([.. page.Select(i => ToDto(i, now))], next, more));
    }

    public async Task<IdentityResult<bool>> RevokeAsync(Guid id, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var context = await caller.GetRlsContextAsync(ct);
        var secretariatFaculties = await caller.FacultyIdsForAsync(AppRoles.FacultySecretariat, ct);
        try
        {
            await using var scope = await unitOfWork.BeginAsync(context, ct);
            await using var db = scope.CreateDbContext<IdentityDbContext>();

            var invitation = await db.UserInvitations.SingleOrDefaultAsync(i => i.Id == id, ct);

            // Undisclosed: another secretariat's invitation looks exactly like one that does not exist.
            if (invitation is null || (!SeesAll(context.Roles) && invitation.InvitedBy != caller.UserId))
            {
                return IdentityResult<bool>.Failed(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The invitation does not exist.");
            }

            // Whoever may not grant a role may not take it away either, also before the account exists. An invitation
            // whose grants cannot be read is revocable only by an administrator.
            var grants = ParseGrants(invitation.Grants);
            var mayRevoke = grants is { Count: > 0 }
                ? grants.All(g => RoleAssignability.Check(context.Roles, secretariatFaculties, g) is null)
                : context.Roles.Contains(AppRoles.Admin, StringComparer.Ordinal);
            if (!mayRevoke)
            {
                var refusal = RoleAssignability.Refusal();
                return IdentityResult<bool>.Failed(refusal.Status, refusal.Code, refusal.Detail);
            }

            if (invitation.Status != "pending" || invitation.ExpiresAt <= now)
            {
                return IdentityResult<bool>.Failed(
                    StatusCodes.Status409Conflict,
                    ErrorCodes.IdentityInvitationNotPending,
                    "Only a pending invitation can be revoked.");
            }

            invitation.Status = "revoked";
            invitation.RevokedBy = caller.UserId;
            invitation.RevokedAt = now;
            await db.SaveChangesAsync(ct);
            await scope.CommitAsync(ct);
            return IdentityResult<bool>.Success(true);
        }
        catch (Exception exception) when (exception is not OperationCanceledException && IdentityErrors.Translate<bool>(exception) is { } failure)
        {
            return failure;
        }
    }

    private static bool SeesAll(IReadOnlyCollection<string> roles) =>
        roles.Contains(AppRoles.Admin, StringComparer.Ordinal) || roles.Contains(AppRoles.GeneralSecretariat, StringComparer.Ordinal);

    // Null when the stored grants are not a JSON list; entries without a role are dropped.
    private static List<RoleGrantDto>? ParseGrants(string json)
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

    private static InvitationDto ToDto(UserInvitation invitation, DateTimeOffset now)
    {
        var grants = ParseGrants(invitation.Grants) ?? [];
        var status = invitation.Status == "pending" && invitation.ExpiresAt <= now ? "expired" : invitation.Status;
        return new InvitationDto(
            invitation.Id,
            invitation.Email,
            grants,
            status,
            invitation.ExpiresAt,
            invitation.InvitedBy,
            invitation.CreatedAt);
    }

    private static InvitationRowResult Refused(int index, string email, string code) => new(index, email, "refused", null, code);

    private async Task<IdentityResult<InvitationResultDto>> InviteOnceAsync(
        IReadOnlyList<InvitationRow?> rows,
        RlsContext context,
        IReadOnlyCollection<Guid> secretariatFaculties,
        CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await using var db = scope.CreateDbContext<IdentityDbContext>();

        var institution = await db.Institutions.AsNoTracking().FirstOrDefaultAsync(ct);
        if (institution is null)
        {
            return IdentityResult<InvitationResultDto>.Failed(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The institution is not set up.");
        }

        var validation = new GrantValidation(db);
        var invitedInThisRequest = new HashSet<string>(StringComparer.Ordinal);
        var results = new List<InvitationRowResult>(rows.Count);
        for (var index = 0; index < rows.Count; index++)
        {
            results.Add(await InviteRowAsync(index, rows[index], context.Roles, secretariatFaculties, institution, validation, db, invitedInThisRequest, now, ct));
        }

        await db.SaveChangesAsync(ct);
        await scope.CommitAsync(ct);
        return IdentityResult<InvitationResultDto>.Success(new InvitationResultDto(SignInUrl(institution.DefaultLanguage), results));
    }

    private async Task<InvitationRowResult> InviteRowAsync(
        int index,
        InvitationRow? row,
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
        var seesAll = SeesAll(callerRoles);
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
            var own = seesAll || pendingFrom.InvitedBy == caller.UserId;
            return new InvitationRowResult(index, email, own ? "already_invited" : NotCreated, null, null);
        }

        var created = new UserInvitation(email, JsonSerializer.Serialize(new[] { grant }, GrantOptions), caller.UserId, now + Lifetime);
        db.UserInvitations.Add(created);
        invitedInThisRequest.Add(email);
        return new InvitationRowResult(index, email, "created", created.Id, null);
    }

    private string SignInUrl(string locale)
    {
        var baseUrl = configuration["Web:BaseUrl"];
        return $"{(string.IsNullOrWhiteSpace(baseUrl) ? DefaultWebBaseUrl : baseUrl).TrimEnd('/')}/{locale}/login";
    }
}
