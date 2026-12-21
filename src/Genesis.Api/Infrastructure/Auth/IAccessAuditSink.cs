using Genesis.Api.Infrastructure.Persistence;

namespace Genesis.Api.Infrastructure.Auth;

/// <summary>A change of who may see or do what, recorded in the audit trail because no audited entity carries it.</summary>
/// <param name="Action">The verb of the audit vocabulary, for example <c>create</c> or <c>delete</c>.</param>
/// <param name="EntityType">The table the change concerns.</param>
/// <param name="EntityId">The row the change concerns; for a row with a composite key, the identifier of its owner.</param>
/// <param name="FacultyId">The faculty the change belongs to, when it belongs to one.</param>
/// <param name="Details">Values that describe the change, without personal data such as e-mail addresses.</param>
public sealed record AccessAuditEvent(
    string Action,
    string EntityType,
    Guid EntityId,
    Guid? FacultyId = null,
    IReadOnlyDictionary<string, string>? Details = null);

/// <summary>
/// Records a change of access in the audit trail. Identity may not call the Audit module (same level, no edge), so it
/// raises this port and Audit implements it: calls go down the module levels and effects go up. The implementation writes
/// through the <see cref="IUnitOfWorkScope"/> it is given, so the event commits or rolls back with the change, and never
/// opens a unit of work of its own.
/// </summary>
public interface IAccessAuditSink
{
    /// <summary>Writes <paramref name="auditEvent"/> inside the caller's transaction.</summary>
    Task RecordAsync(IUnitOfWorkScope scope, AccessAuditEvent auditEvent, CancellationToken ct);
}
