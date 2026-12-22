using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Identity.Domain;
using Genesis.Api.Modules.Identity.Persistence;
using Genesis.Api.Modules.Identity.Public;
using Genesis.Contracts;
using Genesis.Contracts.Identity;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Identity.Application;

/// <summary>Staff invitations: creating them in bulk under the assignability rules, listing and revoking them (D-13).</summary>
internal sealed class InvitationService(IUnitOfWork unitOfWork, ICallerContext caller, TimeProvider clock, IConfiguration configuration, IInvitationIssuer issuer)
{
    /// <summary>Most rows one request may carry.</summary>
    public const int MaxRows = 500;

    private const string DefaultWebBaseUrl = "http://localhost:3000";

    private static readonly string[] Statuses = ["pending", "accepted", "expired", "revoked"];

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

        // Two requests inviting the same new address race on the unique index of pending invitations; the loser retries once
        // and finds the winner's row, which it reports as already invited.
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await InviteOnceAsync(request.Rows, context, ct);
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
        if (!RoleAssignability.SeesAll(context.Roles))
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
            if (invitation is null || (!RoleAssignability.SeesAll(context.Roles) && invitation.InvitedBy != caller.UserId))
            {
                return IdentityResult<bool>.Failed(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The invitation does not exist.");
            }

            // Whoever may not grant a role may not take it away either, also before the account exists. An invitation
            // whose grants cannot be read is revocable only by an administrator.
            var grants = InvitationIssuer.ParseGrants(invitation.Grants);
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

    private static InvitationDto ToDto(UserInvitation invitation, DateTimeOffset now)
    {
        var grants = InvitationIssuer.ParseGrants(invitation.Grants) ?? [];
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

    private async Task<IdentityResult<InvitationResultDto>> InviteOnceAsync(IReadOnlyList<InvitationRow> rows, RlsContext context, CancellationToken ct)
    {
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        var outcome = await issuer.InviteAsync(scope, new InvitationRequest(rows), ct);
        if (outcome is null)
        {
            return IdentityResult<InvitationResultDto>.Failed(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The institution is not set up.");
        }

        await scope.CommitAsync(ct);
        return IdentityResult<InvitationResultDto>.Success(new InvitationResultDto(SignInUrl(outcome.DefaultLanguage), outcome.Rows));
    }

    private string SignInUrl(string locale)
    {
        var baseUrl = configuration["Web:BaseUrl"];
        return $"{(string.IsNullOrWhiteSpace(baseUrl) ? DefaultWebBaseUrl : baseUrl).TrimEnd('/')}/{locale}/login";
    }
}
