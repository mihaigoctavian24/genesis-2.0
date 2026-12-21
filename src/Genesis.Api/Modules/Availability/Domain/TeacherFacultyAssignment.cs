namespace Genesis.Api.Modules.Availability.Domain;

/// <summary>
/// One faculty a teacher is affiliated with. Its key is composite, which the audit interceptor cannot identify, so the
/// changes are written to the audit trail as explicit events.
/// </summary>
internal sealed class TeacherFacultyAssignment
{
    /// <summary>The ways a faculty is affiliated.</summary>
    public static readonly IReadOnlyList<string> Roles = ["tenured", "associate"];

    private TeacherFacultyAssignment()
    {
    }

    public TeacherFacultyAssignment(Guid teacherId, Guid facultyId, string role)
    {
        TeacherId = teacherId;
        FacultyId = facultyId;
        Role = role;
    }

    public Guid TeacherId { get; private set; }

    public Guid FacultyId { get; private set; }

    public string Role { get; set; } = "associate";

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }
}
