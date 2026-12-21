using System.Text.Json;

namespace Genesis.Api.Modules.Audit.Public;

/// <summary>A semantic audit event written explicitly, for changes that do not pass through an audited entity.</summary>
/// <param name="Action">The verb of the P08.63 vocabulary, for example <c>create</c>, <c>update</c>, <c>delete</c>, <c>publish</c> or <c>approve</c>.</param>
/// <param name="EntityType">The table the event concerns.</param>
/// <param name="EntityId">The row the event concerns.</param>
/// <param name="FacultyId">The faculty the event belongs to, when it belongs to one.</param>
/// <param name="Diff">Old and new values of the changed fields, as a JSON object.</param>
/// <param name="Reason">Free-text reason; recorded in the diff under <c>reason</c> when present.</param>
/// <param name="SemesterId">
/// The semester the event belongs to, which keys its retention (P08 §10); when null, the semester of a ledger scope.
/// </param>
public sealed record AuditEntry(
    string Action,
    string EntityType,
    Guid? EntityId,
    Guid? FacultyId = null,
    JsonDocument? Diff = null,
    string? Reason = null,
    Guid? SemesterId = null);
