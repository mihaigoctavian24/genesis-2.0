using Genesis.Api.Infrastructure.Persistence.Auditing;

namespace Genesis.Api.Modules.Identity.Domain;

/// <summary>
/// A group link recorded by e-mail before the student has an account; first sign-in turns it into a
/// <see cref="StudentMembership"/> and deletes it. Inserted and deleted only, never updated.
/// </summary>
internal sealed class PendingStudentMembership
{
    private PendingStudentMembership()
    {
    }

    public PendingStudentMembership(string email, Guid studentGroupId, Guid? createdBy)
    {
        Email = email;
        StudentGroupId = studentGroupId;
        CreatedBy = createdBy;
    }

    /// <summary>The lower-case address.</summary>
    [AuditIgnore]
    public string Email { get; private set; } = string.Empty;

    public Guid StudentGroupId { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
}
