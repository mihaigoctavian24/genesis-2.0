using Genesis.Api.Infrastructure.Persistence.Auditing;

namespace Genesis.Api.Modules.Academic.Domain;

/// <summary>A section of a component: the students of one node of the group tree that attend its sessions together.</summary>
[Audited("component_section")]
internal sealed class ComponentSection
{
    private ComponentSection()
    {
    }

    public ComponentSection(Guid componentId, Guid schedulingFacultyId, string label, int expectedSize)
    {
        Id = Guid.CreateVersion7();
        ComponentId = componentId;
        SchedulingFacultyId = schedulingFacultyId;
        Label = label;
        ExpectedSize = expectedSize;
    }

    public Guid Id { get; private set; }

    public Guid ComponentId { get; private set; }

    public Guid SchedulingFacultyId { get; set; }

    public string Label { get; set; } = string.Empty;

    public int ExpectedSize { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }
}
