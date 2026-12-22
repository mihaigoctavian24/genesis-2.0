using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Exchange.Readers;

namespace Genesis.Api.Modules.Exchange.Application;

/// <summary>How a row compares to the registry once it was applied (or refused).</summary>
internal enum RowClass
{
    Unchanged,
    Updated,
    Created,
    Error,
}

/// <summary>A problem found while applying a row.</summary>
/// <param name="Column">The template column key, or null for the whole row.</param>
/// <param name="Severity">One of <see cref="ImportSeverity"/>.</param>
/// <param name="Code">The stable problem code.</param>
/// <param name="Message">An English description.</param>
/// <param name="Suggestion">A likely correction.</param>
/// <param name="Value">The offending value.</param>
internal sealed record RowIssue(string? Column, string Severity, string Code, string Message, string? Suggestion = null, string? Value = null);

/// <summary>One column of an updated or created row.</summary>
/// <param name="Column">The template column key.</param>
/// <param name="Old">The value before; null for a new entity or an empty value.</param>
/// <param name="New">The value after.</param>
internal sealed record ColumnChange(string Column, string? Old, string? New);

/// <summary>What applying one row did, or would do.</summary>
/// <param name="Class">The classification of the row.</param>
/// <param name="EntityId">The entity the row corresponds to; null for an error.</param>
/// <param name="Changes">The columns that change.</param>
/// <param name="Issues">Errors and warnings of the row.</param>
/// <param name="Signature">
/// Stands for the row in the fingerprint instead of its class and changes, for a row whose outcome depends on a choice made at the
/// commit and not on the data (a room in a building that does not exist yet).
/// </param>
internal sealed record RowOutcome(RowClass Class, Guid? EntityId, IReadOnlyList<ColumnChange> Changes, IReadOnlyList<RowIssue> Issues, string? Signature = null)
{
    public static RowOutcome Unchanged(Guid entityId, IReadOnlyList<RowIssue>? issues = null) => new(RowClass.Unchanged, entityId, [], issues ?? []);

    public static RowOutcome Updated(Guid entityId, IReadOnlyList<ColumnChange> changes, IReadOnlyList<RowIssue>? issues = null) =>
        new(RowClass.Updated, entityId, changes, issues ?? []);

    public static RowOutcome Created(Guid entityId, IReadOnlyList<ColumnChange> changes, IReadOnlyList<RowIssue>? issues = null, string? signature = null) =>
        new(RowClass.Created, entityId, changes, issues ?? [], signature);

    public static RowOutcome Error(IReadOnlyList<RowIssue> issues, string? signature = null) => new(RowClass.Error, null, [], issues, signature);

    public static RowOutcome Error(RowIssue issue, string? signature = null) => new(RowClass.Error, null, [], [issue], signature);
}

/// <summary>The parameters of one run of the import pipeline and the scratch space the handler of the kind keeps for the run.</summary>
internal sealed class ImportContext
{
    private readonly Dictionary<Type, object> _state = [];

    public ImportContext(Guid? facultyId, Guid? semesterId, bool createMissingBuildings)
    {
        FacultyId = facultyId;
        SemesterId = semesterId;
        CreateMissingBuildings = createMissingBuildings;
    }

    /// <summary>The faculty the import is for, for the kinds a faculty owns.</summary>
    public Guid? FacultyId { get; }

    /// <summary>The semester the import is for, when the kind has one.</summary>
    public Guid? SemesterId { get; }

    /// <summary>Whether a room in an unknown building creates the building.</summary>
    public bool CreateMissingBuildings { get; }

    /// <summary>State a handler keeps across the rows of one run; created on first use.</summary>
    public T State<T>()
        where T : class, new()
    {
        if (!_state.TryGetValue(typeof(T), out var value))
        {
            value = new T();
            _state[typeof(T)] = value;
        }

        return (T)value;
    }
}

/// <summary>
/// Applies the rows of one kind of import through the ports of the module that owns the data, so an import row passes the same
/// rules as the API call that makes the same change.
/// </summary>
internal interface IRowHandler
{
    /// <summary>The import kind, one of <see cref="Templates.ImportKinds"/>.</summary>
    string Kind { get; }

    /// <summary>The natural key of a row, the same text for the same entity; empty when the key cannot be formed.</summary>
    string NaturalKey(ImportRow row);

    /// <summary>The natural keys of the rows of the file this row needs to exist first.</summary>
    IEnumerable<string> DependsOn(ImportRow row);

    /// <summary>
    /// Applies the row in <paramref name="scope"/>. Changes are written there and the caller decides whether the scope is
    /// committed; a row that matches the registry exactly must write nothing. A refused row returns an error outcome; the
    /// pipeline rolls back whatever the row had written.
    /// </summary>
    Task<RowOutcome> ApplyAsync(IUnitOfWorkScope scope, ImportRow row, ImportContext context, CancellationToken ct);
}
