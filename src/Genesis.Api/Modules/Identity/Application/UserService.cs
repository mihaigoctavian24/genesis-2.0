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

/// <summary>
/// Account administration: listing, role replacement, suspension, reactivation and deactivation (D-14, D-15). Every write
/// takes the admins lock first, so the set of administrators changes one request at a time and the last active one can
/// never be removed; every change is visible on the target's next request because the cached snapshot is dropped after commit.
/// </summary>
internal sealed class UserService(IUnitOfWork unitOfWork, ICallerContext caller, AccessChangeBus accessChanges, TimeProvider clock)
{
    /// <summary>Longest reason kept with a status change.</summary>
    public const int MaxReasonLength = 500;

    private const int MaxSearchLength = 100;

    private static readonly string[] Statuses = ["active", "suspended", "deactivated"];

    /// <summary>An account with the entity tag of its row.</summary>
    public sealed record View(UserDto User, string ETag);

    public async Task<IdentityResult<Page<UserDto>>> ListAsync(UserQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var errors = new Dictionary<string, string[]>();
        if (query.Status is not null && !Statuses.Contains(query.Status, StringComparer.Ordinal))
        {
            errors["status"] = ["Use active, suspended or deactivated."];
        }

        if (query.Role is not null && !AppRoles.All.Contains(query.Role, StringComparer.Ordinal))
        {
            errors["role"] = ["Use one of the six role codes."];
        }

        if (query.Search is { Length: > MaxSearchLength })
        {
            errors["q"] = [$"Use at most {MaxSearchLength} characters."];
        }

        if (query.Limit is < 1 or > PageCursor.MaxLimit)
        {
            errors["limit"] = [$"Use between 1 and {PageCursor.MaxLimit}."];
        }

        if (errors.Count > 0)
        {
            return IdentityResult<Page<UserDto>>.Invalid(errors);
        }

        DateTimeOffset cursorKey = default;
        Guid cursorId = default;
        if (query.Cursor is not null && !PageCursor.TryDecode(query.Cursor, out cursorKey, out cursorId))
        {
            return IdentityResult<Page<UserDto>>.Failed(StatusCodes.Status400BadRequest, ErrorCodes.MalformedRequest, "The cursor is not valid.");
        }

        var take = query.Limit ?? PageCursor.DefaultLimit;
        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await using var db = scope.CreateDbContext<IdentityDbContext>();

        var users = db.AppUsers.AsNoTracking().AsQueryable();
        if (query.Status is not null)
        {
            users = users.Where(u => u.Status == query.Status);
        }

        if (query.Role is not null || query.FacultyId is not null)
        {
            var role = query.Role;
            var faculty = query.FacultyId;
            users = users.Where(u => db.RoleAssignments.Any(r =>
                r.UserId == u.Id && (role == null || r.Role == role) && (faculty == null || r.FacultyId == faculty)));
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = "%" + query.Search.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
            users = users.Where(u => EF.Functions.ILike(u.Email, pattern, "\\") || EF.Functions.ILike(u.DisplayName, pattern, "\\"));
        }

        if (query.Cursor is not null)
        {
            users = users.Where(u => u.CreatedAt < cursorKey || (u.CreatedAt == cursorKey && u.Id.CompareTo(cursorId) < 0));
        }

        var rows = await users.OrderByDescending(u => u.CreatedAt).ThenByDescending(u => u.Id).Take(take + 1).ToListAsync(ct);
        var more = rows.Count > take;
        var page = rows.Take(take).ToList();
        var ids = page.Select(u => u.Id).ToList();
        var grants = await db.RoleAssignments.AsNoTracking().Where(r => ids.Contains(r.UserId)).ToListAsync(ct);
        var next = more ? PageCursor.Encode(page[^1].CreatedAt, page[^1].Id) : null;
        return IdentityResult<Page<UserDto>>.Success(new Page<UserDto>([.. page.Select(u => ToDto(u, grants))], next, more));
    }

    public async Task<IdentityResult<View>> GetAsync(Guid id, CancellationToken ct)
    {
        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await using var db = scope.CreateDbContext<IdentityDbContext>();

        var user = await db.AppUsers.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id, ct);
        return user is null ? NotFound() : IdentityResult<View>.Success(await ViewAsync(db, user, ct));
    }

    public async Task<IdentityResult<View>> ReplaceRolesAsync(Guid id, UserRolesUpdate request, HttpRequest http, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(http);

        var errors = new Dictionary<string, string[]>();
        var wanted = (request.Roles ?? []).Where(g => g is not null).Distinct().ToList();
        if (wanted.Count == 0)
        {
            errors["roles"] = ["Give at least one role; to remove an account, deactivate it."];
        }

        for (var i = 0; i < wanted.Count; i++)
        {
            if (GrantValidation.Shape(wanted[i]) is { } problem)
            {
                errors[$"roles[{i}]"] = [problem];
            }
        }

        if (errors.Count > 0)
        {
            return IdentityResult<View>.Invalid(errors);
        }

        if (id == caller.UserId)
        {
            return Refused();
        }

        var context = await caller.GetRlsContextAsync(ct);
        var secretariatFaculties = await caller.FacultyIdsForAsync(AppRoles.FacultySecretariat, ct);
        try
        {
            await using var scope = await unitOfWork.BeginAsync(context, ct);
            await using var db = scope.CreateDbContext<IdentityDbContext>();
            await IdentityLock.AcquireAdminsAsync(scope, ct);

            var user = await db.AppUsers.SingleOrDefaultAsync(u => u.Id == id, ct);
            if (user is null)
            {
                return NotFound();
            }

            if (IdentityErrors.CheckPrecondition(http, ConcurrencyHeaders.ForRow(user.Id, user.Version)) is { } precondition)
            {
                return IdentityResult<View>.Failed(precondition);
            }

            var validation = new GrantValidation(db);
            for (var i = 0; i < wanted.Count; i++)
            {
                if (await validation.ValidateAsync(wanted[i], ct) is { } problem)
                {
                    return IdentityResult<View>.Invalid(new Dictionary<string, string[]> { [$"roles[{i}]"] = [problem] });
                }
            }

            var current = await db.RoleAssignments.Where(r => r.UserId == id).ToListAsync(ct);

            // Only an administrator may touch the account of an administrator or of the general secretariat, whichever of
            // its roles the request would change (the same rule as the status endpoints).
            if (!context.Roles.Contains(AppRoles.Admin, StringComparer.Ordinal) && RoleAssignability.IsElevated(current.Select(r => r.Role)))
            {
                return Refused();
            }

            var removed = current.Where(r => !wanted.Contains(new RoleGrantDto(r.Role, r.FacultyId, r.ProgramId))).ToList();
            var added = wanted.Where(g => !current.Any(r => r.Role == g.Role && r.FacultyId == g.FacultyId && r.ProgramId == g.ProgramId)).ToList();

            // Granting and revoking follow the same table: whoever may not grant a role may not take it away either.
            var changed = added.Concat(removed.Select(r => new RoleGrantDto(r.Role, r.FacultyId, r.ProgramId)));
            if (changed.Any(g => RoleAssignability.Check(context.Roles, secretariatFaculties, g) is not null))
            {
                return Refused();
            }

            // An account on a student domain is a student account: it never holds a staff role (D-15).
            if (added.Any(g => g.Role != AppRoles.Student) && await IsStudentAccountAsync(db, user.Email, ct))
            {
                return Refused();
            }

            // Nothing changes: no write, no new entity tag and no audit row for an identical set.
            if (added.Count == 0 && removed.Count == 0)
            {
                return IdentityResult<View>.Success(await ViewAsync(db, user, ct));
            }

            var losesAdmin = user.Status == "active"
                && removed.Any(r => r.Role == AppRoles.Admin)
                && !wanted.Any(g => g.Role == AppRoles.Admin);
            if (losesAdmin && !await OtherActiveAdminExistsAsync(db, id, ct))
            {
                return LastAdmin();
            }

            db.RoleAssignments.RemoveRange(removed);
            foreach (var grant in added)
            {
                db.RoleAssignments.Add(new RoleAssignment(id, grant.Role, grant.FacultyId, grant.ProgramId, caller.UserId));
            }

            // The roles live in other rows, so the account row is written too (same values) to give it a new version for
            // the entity tag; the change then goes through SaveChanges together with the role rows and is audited.
            db.Entry(user).Property(u => u.StatusReason).IsModified = true;
            await db.SaveChangesAsync(ct);
            accessChanges.Invalidate(scope, id);
            var view = await ViewAsync(db, user, ct);
            await scope.CommitAsync(ct);
            return IdentityResult<View>.Success(view);
        }
        catch (Exception exception) when (exception is not OperationCanceledException && IdentityErrors.Translate<View>(exception) is { } failure)
        {
            return failure;
        }
    }

    public Task<IdentityResult<View>> SuspendAsync(Guid id, UserStatusChange? request, CancellationToken ct) =>
        ChangeStatusAsync(id, "suspended", request, ct);

    public Task<IdentityResult<View>> ReactivateAsync(Guid id, UserStatusChange? request, CancellationToken ct) =>
        ChangeStatusAsync(id, "active", request, ct);

    public Task<IdentityResult<View>> DeactivateAsync(Guid id, UserStatusChange? request, CancellationToken ct) =>
        ChangeStatusAsync(id, "deactivated", request, ct);

    private static IdentityResult<View> NotFound() =>
        IdentityResult<View>.Failed(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The user does not exist.");

    private static IdentityResult<View> Refused()
    {
        var refusal = RoleAssignability.Refusal();
        return IdentityResult<View>.Failed(refusal.Status, refusal.Code, refusal.Detail);
    }

    private static IdentityResult<View> LastAdmin() =>
        IdentityResult<View>.Failed(
            StatusCodes.Status409Conflict,
            ErrorCodes.IdentityUserLastAdmin,
            "The change would leave the system without an active administrator.");

    private static Task<bool> OtherActiveAdminExistsAsync(IdentityDbContext db, Guid excluded, CancellationToken ct) =>
        db.RoleAssignments.AsNoTracking()
            .Where(r => r.Role == AppRoles.Admin && r.UserId != excluded)
            .Join(db.AppUsers.Where(u => u.Status == "active"), r => r.UserId, u => u.Id, (r, _) => r.UserId)
            .AnyAsync(ct);

    private static async Task<bool> IsStudentAccountAsync(IdentityDbContext db, string email, CancellationToken ct)
    {
        var institution = await db.Institutions.AsNoTracking().FirstOrDefaultAsync(ct);
        return institution is not null && EmailDomains.IsStudent(EmailDomains.DomainOf(email), institution);
    }

    private static UserDto ToDto(AppUser user, IEnumerable<RoleAssignment> grants) =>
        new(
            user.Id,
            user.Email,
            user.DisplayName,
            user.Status,
            [.. grants.Where(r => r.UserId == user.Id).OrderBy(r => r.Role, StringComparer.Ordinal).ThenBy(r => r.FacultyId).Select(r => new RoleGrantDto(r.Role, r.FacultyId, r.ProgramId))],
            user.CreatedAt);

    private static async Task<View> ViewAsync(IdentityDbContext db, AppUser user, CancellationToken ct)
    {
        var grants = await db.RoleAssignments.AsNoTracking().Where(r => r.UserId == user.Id).ToListAsync(ct);
        return new View(ToDto(user, grants), ConcurrencyHeaders.ForRow(user.Id, user.Version));
    }

    private async Task<IdentityResult<View>> ChangeStatusAsync(Guid id, string target, UserStatusChange? request, CancellationToken ct)
    {
        var reason = request?.Reason?.Trim();
        if (reason is { Length: > MaxReasonLength })
        {
            return IdentityResult<View>.Invalid(new Dictionary<string, string[]> { ["reason"] = [$"Use at most {MaxReasonLength} characters."] });
        }

        if (id == caller.UserId)
        {
            return Refused();
        }

        var context = await caller.GetRlsContextAsync(ct);
        try
        {
            await using var scope = await unitOfWork.BeginAsync(context, ct);
            await using var db = scope.CreateDbContext<IdentityDbContext>();
            await IdentityLock.AcquireAdminsAsync(scope, ct);

            var user = await db.AppUsers.SingleOrDefaultAsync(u => u.Id == id, ct);
            if (user is null)
            {
                return NotFound();
            }

            var roles = await db.RoleAssignments.AsNoTracking().Where(r => r.UserId == id).Select(r => r.Role).ToListAsync(ct);

            // Only an administrator may touch the account of an administrator or of the general secretariat.
            if (!context.Roles.Contains(AppRoles.Admin, StringComparer.Ordinal) && RoleAssignability.IsElevated(roles))
            {
                return Refused();
            }

            var allowed = target switch
            {
                "suspended" => user.Status == "active",
                "deactivated" => user.Status is "active" or "suspended",

                // Deactivation is final (D-15): only a suspension can be lifted.
                _ => user.Status == "suspended",
            };
            if (!allowed)
            {
                return IdentityResult<View>.Failed(
                    StatusCodes.Status409Conflict,
                    ErrorCodes.IdentityUserInvalidTransition,
                    $"An account that is {user.Status} cannot become {target}.");
            }

            var leavesActive = target != "active" && user.Status == "active";
            if (leavesActive && roles.Contains(AppRoles.Admin, StringComparer.Ordinal) && !await OtherActiveAdminExistsAsync(db, id, ct))
            {
                return LastAdmin();
            }

            user.Status = target;
            user.StatusReason = target == "active" || string.IsNullOrEmpty(reason) ? null : reason;
            user.DeactivatedAt = target == "deactivated" ? clock.GetUtcNow() : null;
            await db.SaveChangesAsync(ct);
            accessChanges.Invalidate(scope, id);
            var view = await ViewAsync(db, user, ct);
            await scope.CommitAsync(ct);
            return IdentityResult<View>.Success(view);
        }
        catch (Exception exception) when (exception is not OperationCanceledException && IdentityErrors.Translate<View>(exception) is { } failure)
        {
            return failure;
        }
    }
}

/// <summary>The filters and paging of <c>GET /users</c>.</summary>
/// <param name="Status">Account status filter.</param>
/// <param name="Role">Only accounts holding this role.</param>
/// <param name="FacultyId">Only accounts with a grant scoped to this faculty.</param>
/// <param name="Search">Case-insensitive text found in the e-mail or the display name.</param>
/// <param name="Cursor">The opaque cursor of the page to read.</param>
/// <param name="Limit">Page size, 1 to 200.</param>
internal sealed record UserQuery(string? Status, string? Role, Guid? FacultyId, string? Search, string? Cursor, int? Limit);
