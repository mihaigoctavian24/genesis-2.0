using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Identity.Persistence;
using Genesis.Contracts.Identity;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Identity.Application;

/// <summary>The caller's own account: reading it and changing the language and display name (D-16).</summary>
internal sealed class MeService(IUnitOfWork unitOfWork, ICallerContext caller, PrivacyNotice privacyNotice)
{
    /// <summary>Longest display name accepted.</summary>
    public const int MaxDisplayNameLength = 120;

    private static readonly string[] Languages = ["ro", "en"];

    public async Task<IdentityResult<MeDto>> GetAsync(CancellationToken ct)
    {
        var snapshot = await caller.GetSnapshotAsync(ct);
        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await using var db = scope.CreateDbContext<IdentityDbContext>();

        var user = await db.AppUsers.AsNoTracking()
            .Where(u => u.Id == snapshot.UserId)
            .Select(u => new { u.DisplayName, u.Language, u.Status, u.PrivacyNoticeVersion })
            .SingleOrDefaultAsync(ct);
        return user is null
            ? NotAvailable()
            : IdentityResult<MeDto>.Success(ToDto(snapshot, user.DisplayName, user.Language, user.Status, user.PrivacyNoticeVersion));
    }

    public async Task<IdentityResult<MeDto>> UpdateAsync(MeUpdate request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var errors = new Dictionary<string, string[]>();
        var displayName = request.DisplayName?.Trim();
        if (request.Language is not null && !Languages.Contains(request.Language, StringComparer.Ordinal))
        {
            errors["language"] = ["Use ro or en."];
        }

        if (displayName is not null && (displayName.Length == 0 || displayName.Length > MaxDisplayNameLength))
        {
            errors["displayName"] = [$"Use between 1 and {MaxDisplayNameLength} characters."];
        }

        if (errors.Count > 0)
        {
            return IdentityResult<MeDto>.Invalid(errors);
        }

        var snapshot = await caller.GetSnapshotAsync(ct);
        var context = await caller.GetRlsContextAsync(ct);
        try
        {
            await using var scope = await unitOfWork.BeginAsync(context, ct);
            await using var db = scope.CreateDbContext<IdentityDbContext>();

            var user = await db.AppUsers.SingleOrDefaultAsync(u => u.Id == snapshot.UserId, ct);
            if (user is null)
            {
                return NotAvailable();
            }

            if (request.Language is not null)
            {
                user.Language = request.Language;
            }

            if (displayName is not null)
            {
                user.DisplayName = displayName;
            }

            // Language and display name are not part of the caller snapshot and change no access, so nothing is
            // invalidated and the user's real-time connections stay open.
            await db.SaveChangesAsync(ct);
            await scope.CommitAsync(ct);
            return IdentityResult<MeDto>.Success(ToDto(snapshot, user.DisplayName, user.Language, user.Status, user.PrivacyNoticeVersion));
        }
        catch (Exception exception) when (exception is not OperationCanceledException && IdentityErrors.Translate<MeDto>(exception) is { } failure)
        {
            return failure;
        }
    }

    /// <summary>Records that the caller confirmed the current privacy notice, then returns the caller as <see cref="GetAsync"/> does.</summary>
    public async Task<IdentityResult<MeDto>> ConfirmPrivacyNoticeAsync(PrivacyNoticeConfirmation request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var confirmed = await privacyNotice.ConfirmAsync(request.Version, ct);
        return confirmed.IsSuccess ? await GetAsync(ct) : IdentityResult<MeDto>.Failed(confirmed.Failure);
    }

    private static IdentityResult<MeDto> NotAvailable() =>
        IdentityResult<MeDto>.Failed(
            StatusCodes.Status403Forbidden,
            ErrorCodes.IdentityNotProvisioned,
            "This account cannot use the application. Contact the secretariat.");

    private MeDto ToDto(CallerSnapshot snapshot, string displayName, string language, string status, string? seenVersion)
    {
        var roles = snapshot.Roles.Select(r => new RoleGrantDto(r.Role, r.FacultyId, r.ProgramId)).ToList();
        var isStudent = snapshot.Roles.Any(r => string.Equals(r.Role, AppRoles.Student, StringComparison.Ordinal));
        var elevated = snapshot.Roles.Any(r => AppRoles.ElevatedByMfa.Contains(r.Role, StringComparer.Ordinal));
        return new MeDto(
            snapshot.UserId,
            snapshot.Email ?? string.Empty,
            displayName,
            language,
            status,
            roles,
            snapshot.TeacherId,
            [.. snapshot.StudentGroupIds],
            isStudent && snapshot.StudentGroupIds.Count == 0 ? "student_without_group" : "active",
            new MfaDto(elevated, caller.IsAal2 ? "aal2" : "aal1"),
            privacyNotice.StateOf(seenVersion));
    }
}
