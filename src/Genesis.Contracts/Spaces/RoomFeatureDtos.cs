using System.Text.Json.Serialization;

namespace Genesis.Contracts.Spaces;

/// <summary>A room feature of the editable catalog (SRS-SPA-04).</summary>
/// <param name="Key">Catalog key, <c>^[a-z][a-z0-9_]*$</c>; the key a room's <c>features</c> object uses.</param>
/// <param name="LabelRo">Romanian label.</param>
/// <param name="LabelEn">English label.</param>
/// <param name="ValueType">One of <c>boolean</c>, <c>integer</c>, <c>enum</c>, <c>text</c>.</param>
/// <param name="Options">The allowed values of an <c>enum</c> feature; null for every other type.</param>
/// <param name="IsFilterable">Whether the room search offers the feature as a filter.</param>
/// <param name="SortOrder">Position in the catalog listing.</param>
public sealed record RoomFeatureDto(
    string Key,
    string LabelRo,
    string LabelEn,
    string ValueType,
    IReadOnlyList<string>? Options,
    bool IsFilterable,
    int SortOrder);

/// <summary>Body of <c>PUT /room-features/{key}</c>: creates the feature or replaces its definition.</summary>
/// <param name="LabelRo">Romanian label.</param>
/// <param name="LabelEn">English label.</param>
/// <param name="ValueType">One of <c>boolean</c>, <c>integer</c>, <c>enum</c>, <c>text</c>.</param>
/// <param name="Options">The allowed values; required and non-empty for <c>enum</c>, absent otherwise.</param>
/// <param name="IsFilterable">Whether the room search offers the feature as a filter.</param>
/// <param name="SortOrder">Position in the catalog listing.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RoomFeatureUpsert(
    string LabelRo,
    string LabelEn,
    string ValueType,
    IReadOnlyList<string>? Options = null,
    bool IsFilterable = true,
    int SortOrder = 0);
