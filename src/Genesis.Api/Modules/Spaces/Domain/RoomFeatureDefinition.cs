namespace Genesis.Api.Modules.Spaces.Domain;

/// <summary>
/// An entry of the room-feature catalog. Changes are written to the audit trail by the catalog service, as events keyed by a
/// deterministic identifier of the key, because the audit trail identifies a row by a Guid and this table's key is text.
/// </summary>
internal sealed class RoomFeatureDefinition
{
    private RoomFeatureDefinition()
    {
    }

    public RoomFeatureDefinition(string key)
    {
        Key = key;
    }

    public string Key { get; private set; } = string.Empty;

    public string LabelRo { get; set; } = string.Empty;

    public string LabelEn { get; set; } = string.Empty;

    public string ValueType { get; set; } = string.Empty;

    /// <summary>A JSON array of strings, stored as <c>jsonb</c>; null unless the type is <c>enum</c>.</summary>
    public string? OptionsJson { get; set; }

    public bool IsFilterable { get; set; } = true;

    public int SortOrder { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }
}
