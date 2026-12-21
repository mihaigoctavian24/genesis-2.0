using Genesis.Api.Infrastructure.Persistence.Auditing;

namespace Genesis.Api.Modules.Identity.Domain;

/// <summary>An invitation to join with a set of role grants; at most one is pending per address.</summary>
[Audited("user_invitation")]
internal sealed class UserInvitation
{
    private UserInvitation()
    {
    }

    public UserInvitation(string email, string grants, Guid? invitedBy, DateTimeOffset expiresAt)
    {
        Id = Guid.CreateVersion7();
        Email = email;
        Grants = grants;
        InvitedBy = invitedBy;
        ExpiresAt = expiresAt;
    }

    public Guid Id { get; private set; }

    [AuditIgnore]
    public string Email { get; private set; } = string.Empty;

    /// <summary>The role grants as a JSON array.</summary>
    public string Grants { get; private set; } = "[]";

    public Guid? InvitedBy { get; private set; }

    public string Status { get; set; } = "pending";

    public DateTimeOffset ExpiresAt { get; set; }

    public Guid? AcceptedUserId { get; set; }

    public DateTimeOffset? AcceptedAt { get; set; }

    public Guid? RevokedBy { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public Guid? EmailOutboxId { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }
}
