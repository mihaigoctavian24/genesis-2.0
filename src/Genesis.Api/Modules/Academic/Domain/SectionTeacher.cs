namespace Genesis.Api.Modules.Academic.Domain;

/// <summary>The parts a teacher has in a section.</summary>
internal static class SectionTeacherRoles
{
    public const string Main = "main";
    public const string Assistant = "assistant";

    public static IReadOnlyList<string> All { get; } = [Main, Assistant];
}

/// <summary>
/// A teacher of a section. It has no audit event of its own: the key is two identifiers, which the audit trail cannot identify;
/// a change of the teachers of a section is audited by the section's own audit event.
/// </summary>
internal sealed class SectionTeacher
{
    private SectionTeacher()
    {
    }

    public SectionTeacher(Guid sectionId, Guid teacherId, string role)
    {
        SectionId = sectionId;
        TeacherId = teacherId;
        Role = role;
    }

    public Guid SectionId { get; private set; }

    public Guid TeacherId { get; private set; }

    public string Role { get; set; } = SectionTeacherRoles.Main;

    public Guid? CreatedBy { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }
}
