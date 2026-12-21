using Genesis.Api.Infrastructure.Persistence;

namespace Genesis.Api.Modules.Audit.Public;

/// <summary>Writes audit events on the connection and transaction of a unit of work, so they commit or roll back with the change.</summary>
public interface IAuditWriter
{
    /// <summary>
    /// Inserts one <c>audit_event</c> row. The actor, channel, context and correlation id come from the scope;
    /// the moment is the database transaction time. When the insert fails the scope is marked failed, so the change
    /// the event records cannot commit without it.
    /// </summary>
    Task WriteAsync(IUnitOfWorkScope scope, AuditEntry entry, CancellationToken ct = default);
}
