namespace Genesis.Api.Modules.Academic.Domain;

/// <summary>The joint types of an audience.</summary>
internal static class JointTypes
{
    public const string None = "none";
}

/// <summary>
/// A student group an offering is taught to. It has no audit event of its own: the key is two identifiers, which the audit
/// trail cannot identify, and the offering that owns it is audited.
/// </summary>
internal sealed class OfferingAudience
{
    private OfferingAudience()
    {
    }

    public OfferingAudience(Guid offeringId, Guid studentGroupId, bool isPrimary)
    {
        OfferingId = offeringId;
        StudentGroupId = studentGroupId;
        IsPrimary = isPrimary;
    }

    public Guid OfferingId { get; private set; }

    public Guid StudentGroupId { get; private set; }

    public bool IsPrimary { get; set; }

    public string JointType { get; set; } = JointTypes.None;

    public string Status { get; set; } = "accepted";

    public Guid? RequestedBy { get; set; }

    public Guid? AcceptedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public string? Comment { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }
}
