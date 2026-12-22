using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Identity.Persistence;
using Genesis.Contracts.Identity;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Identity.Application;

/// <summary>
/// The privacy notice an account confirms (GDPR art. 13). The version in force comes from configuration; the server keeps
/// the version each account last confirmed, so the notice shows once per version and not once per browser.
/// </summary>
internal sealed class PrivacyNotice(
    IUnitOfWork unitOfWork,
    ICallerContext caller,
    IAccessAuditSink audit,
    IConfiguration configuration,
    TimeProvider time)
{
    /// <summary>Configuration key of the version in force.</summary>
    public const string VersionSetting = "Identity:PrivacyNotice:CurrentVersion";

    /// <summary>The version in force when the configuration names none.</summary>
    public const string DefaultVersion = "2027-01-v1";

    /// <summary>The version of the notice in force.</summary>
    public string CurrentVersion =>
        configuration[VersionSetting] is { Length: > 0 } configured ? configured : DefaultVersion;

    /// <summary>The caller's standing with the notice, as <see cref="MeDto"/> carries it.</summary>
    public PrivacyNoticeDto StateOf(string? seenVersion) => new(CurrentVersion, seenVersion);

    /// <summary>
    /// Records that the caller confirmed <paramref name="version"/>. Only the current version is accepted; confirming it again
    /// changes nothing and writes no second audit event.
    /// </summary>
    public async Task<IdentityResult<string>> ConfirmAsync(string? version, CancellationToken ct)
    {
        if (!string.Equals(version, CurrentVersion, StringComparison.Ordinal))
        {
            return IdentityResult<string>.Failed(
                StatusCodes.Status422UnprocessableEntity,
                ErrorCodes.IdentityPrivacyNoticeVersionMismatch,
                "Only the current version of the privacy notice can be confirmed.",
                new Dictionary<string, string[]> { ["version"] = ["This is not the current version of the privacy notice."] });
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
                return IdentityResult<string>.Failed(
                    StatusCodes.Status403Forbidden,
                    ErrorCodes.IdentityNotProvisioned,
                    "This account cannot use the application. Contact the secretariat.");
            }

            if (!string.Equals(user.PrivacyNoticeVersion, CurrentVersion, StringComparison.Ordinal))
            {
                user.PrivacyNoticeVersion = CurrentVersion;
                user.PrivacyNoticeSeenAt = time.GetUtcNow();
                await db.SaveChangesAsync(ct);
                await audit.RecordAsync(
                    scope,
                    new AccessAuditEvent(
                        "privacy_notice.confirmed",
                        "app_user",
                        user.Id,
                        Details: new Dictionary<string, string> { ["version"] = CurrentVersion }),
                    ct);
                await scope.CommitAsync(ct);
            }

            return IdentityResult<string>.Success(CurrentVersion);
        }
        catch (Exception exception) when (exception is not OperationCanceledException && IdentityErrors.Translate<string>(exception) is { } failure)
        {
            return failure;
        }
    }
}
