using System.Text.Json;

namespace Genesis.Api.Modules.Audit.Domain;

/// <summary>One immutable entry of the audit trail.</summary>
internal sealed class AuditEvent
{
    public Guid Id { get; set; }

    public DateTimeOffset At { get; private set; }

    public Guid? ActorId { get; set; }

    public string ActorKind { get; set; } = "user";

    public Guid? OnBehalfOf { get; set; }

    public string Context { get; set; } = "user";

    public Guid? ContextRef { get; set; }

    public string Channel { get; set; } = "app";

    public string Entity { get; set; } = string.Empty;

    public Guid EntityId { get; set; }

    public string Action { get; set; } = string.Empty;

    public JsonDocument? Diff { get; set; }

    public Guid? FacultyId { get; set; }

    public Guid? SemesterId { get; set; }

    public Guid? CorrelationId { get; set; }
}
