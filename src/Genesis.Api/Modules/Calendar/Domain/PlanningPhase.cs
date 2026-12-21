using Genesis.Api.Infrastructure.Persistence.Auditing;

namespace Genesis.Api.Modules.Calendar.Domain;

/// <summary>One of the planning phases 0 to 5 of a semester, with its dates.</summary>
[Audited("planning_phase")]
internal sealed class PlanningPhase
{
    private PlanningPhase()
    {
    }

    public PlanningPhase(Guid semesterId, short phaseNo, DateOnly startsOn, DateOnly endsOn)
    {
        SemesterId = semesterId;
        PhaseNo = phaseNo;
        Name = CanonicalLabels.Phase(phaseNo);
        StartsOn = startsOn;
        EndsOn = endsOn;
    }

    public Guid SemesterId { get; private set; }

    public short PhaseNo { get; private set; }

    public string Name { get; set; } = string.Empty;

    public DateOnly StartsOn { get; set; }

    public DateOnly EndsOn { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }
}
