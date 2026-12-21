using Genesis.Api.Infrastructure.Persistence.Auditing;

namespace Genesis.Api.Modules.Availability.Domain;

/// <summary>
/// A teacher record, mapped only as far as linking it to an application user needs: the teacher's own data is owned by the
/// academic structure and is not read or written here.
/// </summary>
[Audited("teacher")]
internal sealed class Teacher
{
    private Teacher()
    {
    }

    public Guid Id { get; private set; }

    [AuditIgnore]
    public string Email { get; private set; } = string.Empty;

    /// <summary>The application user the record belongs to; set once, on the user's first sign-in.</summary>
    public Guid? UserId { get; set; }

    /// <summary>The teacher's primary faculty, recorded on the audit event.</summary>
    public Guid FacultyId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }
}
