using System.Data.Common;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.Persistence.Auditing;
using Genesis.Api.Modules.Audit.Public;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Genesis.Api.Modules.Audit.Application;

/// <summary>
/// Turns the changes of <see cref="AuditedAttribute"/> entities into audit events on the same connection and
/// transaction as the change (D-16). One instance serves one unit of work; the events are written after the
/// entity rows were saved and before the scope commits, so both become durable together or not at all: when an event
/// cannot be written the scope is marked failed and refuses to commit. As a command interceptor it refuses writes to
/// audited tables that do not come from SaveChanges (<see cref="AuditBypassGuard"/>).
/// </summary>
internal sealed class AuditSaveChangesInterceptor(IUnitOfWorkScope scope, IAuditWriter writer) : SaveChangesInterceptor, IDbCommandInterceptor
{
    private static readonly HashSet<string> Skipped = ["Version", "CreatedAt", "UpdatedAt"];

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly ConditionalWeakTable<DbContext, List<AuditEntry>> _pending = [];

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is { } context && HasAuditedChanges(context))
        {
            throw new NotSupportedException("Audited entities must be saved with SaveChangesAsync so the audit event is written in the same transaction.");
        }

        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context)
        {
            var entries = Collect(context);
            _pending.Remove(context);
            if (entries.Count > 0)
            {
                _pending.Add(context, entries);
            }
        }

        return ValueTask.FromResult(result);
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context && _pending.TryGetValue(context, out var entries))
        {
            _pending.Remove(context);
            try
            {
                foreach (var entry in entries)
                {
                    await writer.WriteAsync(scope, entry, cancellationToken);
                    entry.Diff?.Dispose();
                }
            }
            catch
            {
                // The entity rows are already in the transaction, and EF rolled back only to the savepoint around the
                // audit insert: committing now would keep the change without its event, so the scope may only roll back.
                scope.MarkFailed();
                throw;
            }
        }

        return result;
    }

    public InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
    {
        AuditBypassGuard.Check(command, eventData);
        return result;
    }

    public ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        AuditBypassGuard.Check(command, eventData);
        return ValueTask.FromResult(result);
    }

    public InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        AuditBypassGuard.Check(command, eventData);
        return result;
    }

    public ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        AuditBypassGuard.Check(command, eventData);
        return ValueTask.FromResult(result);
    }

    public InterceptionResult<object> ScalarExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<object> result)
    {
        AuditBypassGuard.Check(command, eventData);
        return result;
    }

    public ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
    {
        AuditBypassGuard.Check(command, eventData);
        return ValueTask.FromResult(result);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        Discard(eventData.Context);
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Discard(eventData.Context);
        return Task.CompletedTask;
    }

    public override void SaveChangesCanceled(DbContextEventData eventData)
    {
        Discard(eventData.Context);
    }

    public override Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default)
    {
        Discard(eventData.Context);
        return Task.CompletedTask;
    }

    private static bool HasAuditedChanges(DbContext context)
    {
        context.ChangeTracker.DetectChanges();
        return context.ChangeTracker.Entries().Any(entry =>
            entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
            && entry.Metadata.ClrType.GetCustomAttribute<AuditedAttribute>() is not null);
    }

    private static List<AuditEntry> Collect(DbContext context)
    {
        var result = new List<AuditEntry>();
        context.ChangeTracker.DetectChanges();
        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)
                || entry.Metadata.ClrType.GetCustomAttribute<AuditedAttribute>() is not { } audited)
            {
                continue;
            }

            // Fails closed: an audited entity whose key the trail cannot identify would otherwise be saved without its event.
            if (EntityKey(entry.Metadata) is not var (idProperty, rowKey))
            {
                throw new NotSupportedException(
                    $"[Audited] {entry.Metadata.ClrType.Name} has a key shape the audit trail cannot identify: a single Guid key or a composite key led by the Guid SemesterId is required.");
            }

            var entityId = (Guid)entry.Property(idProperty).CurrentValue!;
            var action = entry.State switch
            {
                EntityState.Added => "create",
                EntityState.Deleted => "delete",
                _ => "update",
            };

            var diff = Diff(entry, rowKey);

            // The key parts that locate the row are listed on an update too, so they do not count as a change.
            if (action == "update" && diff.Count == rowKey.Count)
            {
                continue;
            }

            result.Add(new AuditEntry(
                action,
                audited.Category,
                entityId,
                GuidOf(entry, "FacultyId"),
                JsonSerializer.SerializeToDocument(diff, JsonOptions),
                SemesterId: GuidOf(entry, audited.SemesterKey ?? "SemesterId")));
        }

        return result;
    }

    // The audit event's entity id and the key parts that stay in the diff. A single Guid key is the entity id. A composite
    // key whose first part is the Guid SemesterId (the rows owned by a semester, such as its weeks) uses the semester as
    // the entity id and keeps the remaining parts in the diff, since they identify the row inside the semester.
    // Any other key shape has no entity id: Collect refuses the save rather than drop the event.
    private static (string IdProperty, HashSet<string> RowKey)? EntityKey(IEntityType type)
    {
        var key = type.FindPrimaryKey()?.Properties;
        return key switch
        {
            [{ ClrType: var keyType } single] when keyType == typeof(Guid) => (single.Name, []),
            [{ ClrType: var firstType, Name: "SemesterId" } first, _, ..] when firstType == typeof(Guid) =>
                (first.Name, [.. key.Skip(1).Select(part => part.Name)]),
            _ => null,
        };
    }

    // [AuditIgnore] values (personal data) never enter the diff; a change to one is still recorded, as a redacted marker,
    // so an update that touches only such fields (an e-mail address, for instance) still leaves an event.
    private static SortedDictionary<string, object> Diff(EntityEntry entry, HashSet<string> rowKey)
    {
        var table = StoreObjectIdentifier.Create(entry.Metadata, StoreObjectType.Table);
        var diff = new SortedDictionary<string, object>(StringComparer.Ordinal);
        foreach (var property in entry.Properties)
        {
            var metadata = property.Metadata;
            var isRowKey = rowKey.Contains(metadata.Name);
            if (Skipped.Contains(metadata.Name) || (metadata.IsPrimaryKey() && !isRowKey) || metadata.IsConcurrencyToken)
            {
                continue;
            }

            var ignored = metadata.PropertyInfo?.GetCustomAttribute<AuditIgnoreAttribute>() is not null;
            var column = (table is { } id ? metadata.GetColumnName(id) : metadata.GetColumnName()) ?? metadata.Name;
            switch (entry.State)
            {
                case EntityState.Added when !ignored:
                    if (property.CurrentValue is not null)
                    {
                        diff[column] = new DiffValue(null, Stored(metadata, property.CurrentValue));
                    }

                    break;
                case EntityState.Deleted when !ignored:
                    diff[column] = new DiffValue(Stored(metadata, property.OriginalValue), null);
                    break;
                case EntityState.Modified when isRowKey:
                    diff[column] = new DiffValue(Stored(metadata, property.OriginalValue), Stored(metadata, property.CurrentValue));
                    break;
                case EntityState.Modified:
                    if (property.IsModified && !Equals(property.OriginalValue, property.CurrentValue)
                        && !ValueEquals(property.OriginalValue, property.CurrentValue))
                    {
                        diff[column] = ignored
                            ? RedactedChange.Instance
                            : new DiffValue(Stored(metadata, property.OriginalValue), Stored(metadata, property.CurrentValue));
                    }

                    break;
            }
        }

        return diff;
    }

    // The value as the column stores it: a property mapped through a value converter (a week mask, stored as bigint) is
    // recorded in its provider shape, so the event under a column name holds that column's value, not the CLR object.
    private static object? Stored(IProperty property, object? value) =>
        value is null ? null : property.GetTypeMapping().Converter?.ConvertToProvider(value) ?? value;

    // The faculty and the semester an event belongs to, read from the entity when it has such a property.
    private static Guid? GuidOf(EntityEntry entry, string propertyName) =>
        entry.Metadata.FindProperty(propertyName) is { ClrType: var type } && (type == typeof(Guid?) || type == typeof(Guid))
            ? entry.Property(propertyName).CurrentValue as Guid?
            : null;

    // Arrays compare by content, not reference.
    private static bool ValueEquals(object? left, object? right) =>
        left is Array a && right is Array b && a.Length == b.Length && a.Cast<object?>().SequenceEqual(b.Cast<object?>());

    private void Discard(DbContext? context)
    {
        if (context is not null)
        {
            _pending.Remove(context);
        }
    }

    private sealed record DiffValue(object? Old, object? New);

    /// <summary>Serialized as <c>{"changed": true}</c>: the field changed, its values are not recorded.</summary>
    private sealed record RedactedChange(bool Changed)
    {
        public static RedactedChange Instance { get; } = new(true);
    }
}
