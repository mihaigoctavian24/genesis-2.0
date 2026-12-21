using System.Text.Json;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Audit.Public;

namespace Genesis.Api.Modules.Audit.Application;

/// <summary>Writes the access changes other modules raise as semantic audit events on the caller's scope.</summary>
internal sealed class AccessAuditSink(IAuditWriter writer) : IAccessAuditSink
{
    public Task RecordAsync(IUnitOfWorkScope scope, AccessAuditEvent auditEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(auditEvent);

        var diff = auditEvent.Details is { Count: > 0 } details ? JsonSerializer.SerializeToDocument(details) : null;
        return writer.WriteAsync(
            scope,
            new AuditEntry(auditEvent.Action, auditEvent.EntityType, auditEvent.EntityId, auditEvent.FacultyId, diff),
            ct);
    }
}
