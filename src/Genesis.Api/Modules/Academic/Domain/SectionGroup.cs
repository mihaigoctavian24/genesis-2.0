namespace Genesis.Api.Modules.Academic.Domain;

/// <summary>
/// A student group a section is made of. It has no audit event of its own: the key is two identifiers, which the audit trail
/// cannot identify, and the section that owns it is audited.
/// </summary>
internal sealed class SectionGroup
{
    private SectionGroup()
    {
    }

    public SectionGroup(Guid sectionId, Guid studentGroupId)
    {
        SectionId = sectionId;
        StudentGroupId = studentGroupId;
    }

    public Guid SectionId { get; private set; }

    public Guid StudentGroupId { get; private set; }

    public Guid? CreatedBy { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }
}
