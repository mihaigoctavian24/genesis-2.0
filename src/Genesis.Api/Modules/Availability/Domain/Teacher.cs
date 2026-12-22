using Genesis.Api.Infrastructure.Persistence.Auditing;

namespace Genesis.Api.Modules.Availability.Domain;

/// <summary>
/// A teacher of the university: one record whichever faculties they teach in, unique by e-mail address without regard to case.
/// The name, the title and the address are personal data and never enter the audit diff.
/// </summary>
[Audited("teacher")]
internal sealed class Teacher
{
    /// <summary>The ways a teacher is employed.</summary>
    public static readonly IReadOnlyList<string> Employments = ["tenured", "associate", "external"];

    private Teacher()
    {
    }

    public Teacher(string email, string fullName, Guid facultyId, string employment)
    {
        Id = Guid.CreateVersion7();
        Email = email;
        FullName = fullName;
        FacultyId = facultyId;
        Employment = employment;
    }

    public Guid Id { get; private set; }

    [AuditIgnore]
    public string Email { get; private set; } = string.Empty;

    [AuditIgnore]
    public string FullName { get; set; } = string.Empty;

    [AuditIgnore]
    public string? AcademicTitle { get; set; }

    /// <summary>The application user the record belongs to; set once, on the user's first sign-in.</summary>
    public Guid? UserId { get; set; }

    /// <summary>The teacher's primary faculty, recorded on the audit event.</summary>
    public Guid FacultyId { get; set; }

    public Guid? DepartmentId { get; set; }

    public string Employment { get; set; } = "associate";

    /// <summary>A JSON object, stored as <c>jsonb</c>.</summary>
    public string PreferencesJson { get; set; } = "{}";

    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }
}
