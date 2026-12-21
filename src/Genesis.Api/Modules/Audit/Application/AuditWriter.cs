using System.Text.Json;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Audit.Domain;
using Genesis.Api.Modules.Audit.Persistence;
using Genesis.Api.Modules.Audit.Public;

namespace Genesis.Api.Modules.Audit.Application;

internal sealed class AuditWriter : IAuditWriter
{
    public async Task WriteAsync(IUnitOfWorkScope scope, AuditEntry entry, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.EntityId is not { } entityId)
        {
            throw new ArgumentException("An audit event needs the id of the entity it concerns.", nameof(entry));
        }

        try
        {
            var context = scope.Context;
            var auditEvent = new AuditEvent
            {
                Id = Guid.CreateVersion7(),
                ActorId = context.UserId,
                ActorKind = context.ActorKind,
                OnBehalfOf = context.OnBehalfOf,
                Context = ContextOf(context.Kind),
                ContextRef = context.ContextRef,
                Channel = ChannelOf(context.Channel),
                Entity = entry.EntityType,
                EntityId = entityId,
                Action = entry.Action,
                Diff = WithReason(entry),
                FacultyId = entry.FacultyId,
                SemesterId = entry.SemesterId ?? scope.LedgerSemesterId,
                CorrelationId = CorrelationIds.Current(),
            };

            await using var db = scope.CreateDbContext<AuditDbContext>();
            db.AuditEvents.Add(auditEvent);
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            // The change the event records stays in the transaction; it must not commit without its event.
            scope.MarkFailed();
            throw;
        }
    }

    // The unit-of-work context kind names the transport of the request; the audit trail names the cause. An unknown kind
    // or channel (a typo such as "worker_job") is refused rather than recorded as an ordinary user action in the app.
    private static string ContextOf(string kind) => kind switch
    {
        "api" or "user" => "user",
        "apply_proposal" or "escalation" or "override" or "run" or "system_job" or "retention" => kind,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown context kind; the audit trail cannot attribute the change."),
    };

    private static string ChannelOf(string channel) => channel switch
    {
        "api" or "app" => "app",
        "email_token" => "email_token",
        "system" or "worker" => "system",
        _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, "Unknown channel; the audit trail cannot attribute the change."),
    };

    private static JsonDocument? WithReason(AuditEntry entry)
    {
        if (entry.Reason is null)
        {
            return entry.Diff;
        }

        var node = entry.Diff is null
            ? new System.Text.Json.Nodes.JsonObject()
            : System.Text.Json.Nodes.JsonNode.Parse(entry.Diff.RootElement.GetRawText())?.AsObject() ?? new System.Text.Json.Nodes.JsonObject();
        node["reason"] = entry.Reason;
        return JsonSerializer.SerializeToDocument(node);
    }
}
