using Genesis.Api.Infrastructure.Persistence.Auditing;

namespace Genesis.Api.Modules.Identity.Domain;

/// <summary>A role granted to a user, optionally scoped to a faculty or a program.</summary>
[Audited("role_assignment")]
internal sealed class RoleAssignment
{
    private RoleAssignment()
    {
    }

    public RoleAssignment(Guid userId, string role, Guid? facultyId = null, Guid? programId = null, Guid? grantedBy = null)
    {
        Id = Guid.CreateVersion7();
        UserId = userId;
        Role = role;
        FacultyId = facultyId;
        ProgramId = programId;
        GrantedBy = grantedBy;
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public string Role { get; private set; } = string.Empty;

    public Guid? FacultyId { get; private set; }

    public Guid? ProgramId { get; private set; }

    public Guid? GrantedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }
}
