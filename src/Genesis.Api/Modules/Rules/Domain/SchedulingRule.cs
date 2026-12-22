using Genesis.Api.Infrastructure.Persistence.Auditing;

namespace Genesis.Api.Modules.Rules.Domain;

/// <summary>
/// A restriction a faculty secretariat introduced for a target in a semester (R-03). The target is polymorphic and has no foreign
/// key: <see cref="TargetKind"/> says where <see cref="TargetId"/> points, so a rule can outlive its target (see
/// <c>RuleDto.TargetMissing</c>). The owner faculty is recorded on the audit event as the event's faculty.
/// </summary>
[Audited("scheduling_rule")]
internal sealed class SchedulingRule
{
    /// <summary>Largest weight of a soft rule.</summary>
    public const int MaxWeight = 1000;

    /// <summary>Most characters of the note.</summary>
    public const int MaxNoteLength = 500;

    private SchedulingRule()
    {
    }

    public SchedulingRule(Guid semesterId, Guid ownerFacultyId, string targetKind, Guid targetId, string ruleType, string paramsJson, string strength, int? weight)
    {
        Id = Guid.CreateVersion7();
        SemesterId = semesterId;
        FacultyId = ownerFacultyId;
        TargetKind = targetKind;
        TargetId = targetId;
        RuleType = ruleType;
        ParamsJson = paramsJson;
        Strength = strength;
        Weight = weight;
    }

    public Guid Id { get; private set; }

    public Guid SemesterId { get; private set; }

    /// <summary>The faculty that owns the rule (<c>owner_faculty_id</c>); named so the audit trail records it as the event's faculty.</summary>
    public Guid FacultyId { get; private set; }

    public string TargetKind { get; private set; } = string.Empty;

    public Guid TargetId { get; private set; }

    public string RuleType { get; private set; } = string.Empty;

    /// <summary>A JSON object that follows the schema of <see cref="RuleType"/>, stored as <c>jsonb</c>.</summary>
    public string ParamsJson { get; set; } = "{}";

    public string Strength { get; set; } = RuleStrengths.Hard;

    /// <summary>Null for a hard rule, 1 to 1000 for a soft one.</summary>
    public int? Weight { get; set; }

    public bool IsActive { get; set; } = true;

    public string? Note { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }
}
