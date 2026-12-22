using Genesis.Api.Infrastructure.Persistence.Auditing;

namespace Genesis.Api.Modules.Identity.Domain;

/// <summary>An application user; the id is the identity provider's subject.</summary>
[Audited("app_user")]
internal sealed class AppUser
{
    private AppUser()
    {
    }

    public AppUser(Guid id, string email, string displayName)
    {
        Id = id;
        Email = email;
        DisplayName = displayName;
    }

    public Guid Id { get; private set; }

    [AuditIgnore]
    public string Email { get; set; } = string.Empty;

    [AuditIgnore]
    public string DisplayName { get; set; } = string.Empty;

    public string Language { get; set; } = "ro";

    public string Status { get; set; } = "active";

    public string? StatusReason { get; set; }

    public DateTimeOffset? DeactivatedAt { get; set; }

    public Guid? InvitationId { get; set; }

    public DateTimeOffset? LastLoginAt { get; set; }

    /// <summary>The last version of the privacy notice the account confirmed, or null before the first confirmation.</summary>
    [AuditIgnore]
    public string? PrivacyNoticeVersion { get; set; }

    /// <summary>When <see cref="PrivacyNoticeVersion"/> was confirmed.</summary>
    [AuditIgnore]
    public DateTimeOffset? PrivacyNoticeSeenAt { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }
}
