using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Spaces.Domain;
using Genesis.Api.Modules.Spaces.Public;
using Genesis.Contracts;
using Genesis.Contracts.Spaces;

namespace Genesis.Api.Modules.Spaces.Application;

/// <summary>The buildings with the entity tag of the collection.</summary>
/// <param name="Buildings">The buildings by code.</param>
/// <param name="ETag">The collection entity tag.</param>
internal sealed record BuildingsView(IReadOnlyList<BuildingDto> Buildings, string ETag);

/// <summary>The room-feature catalog with the entity tag of the collection.</summary>
/// <param name="Features">The catalog by sort order, then key.</param>
/// <param name="ETag">The collection entity tag.</param>
internal sealed record RoomFeaturesView(IReadOnlyList<RoomFeatureDto> Features, string ETag);

/// <summary>A catalog entry with the entity tag of its row.</summary>
/// <param name="Feature">The entry in its API form.</param>
/// <param name="ETag">The row's entity tag.</param>
internal sealed record RoomFeatureView(RoomFeatureDto Feature, string ETag);

/// <summary>One page of a room search with the entity tag of that page.</summary>
/// <param name="Page">The rooms, with the cursor of the next page.</param>
/// <param name="ETag">The tag of the query and of every room on the page.</param>
internal sealed record RoomsView(Page<RoomDto> Page, string ETag);

/// <summary>The mapping of Spaces rows to their API form and the entity tags they are served under.</summary>
internal static class SpacesViews
{
    /// <summary>The identifier the entity tag of a catalog row is made from; the catalog is keyed by text, the tag by a Guid.</summary>
    public static Guid KeyId(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        Span<byte> bytes = stackalloc byte[16];
        SHA256.HashData(Encoding.UTF8.GetBytes("room_feature_definition:" + key)).AsSpan(0, 16).CopyTo(bytes);

        // Version 8 (custom) with the RFC 4122 variant: a name-derived identifier that cannot collide with a version 7 one.
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x80);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true);
    }

    public static BuildingDto ToDto(Building building) =>
        new(building.Id, building.Code, building.Name, building.Address, ParseOrNull(building.GeoJson), building.IsActive);

    public static BuildingInfo ToInfo(Building building) =>
        new(ToDto(building), ConcurrencyHeaders.ForRow(building.Id, building.Version));

    public static string CollectionTag(string scope, IEnumerable<string> rowTags) =>
        ConcurrencyHeaders.ForCollection(scope, rowTags.Select(tag => (tag, 0u)));

    public static RoomFeatureDto ToDto(RoomFeatureDefinition definition) =>
        new(
            definition.Key,
            definition.LabelRo,
            definition.LabelEn,
            definition.ValueType,
            definition.OptionsJson is null ? null : JsonSerializer.Deserialize<string[]>(definition.OptionsJson),
            definition.IsFilterable,
            definition.SortOrder);

    public static RoomFeatureView ToView(RoomFeatureDefinition definition) =>
        new(ToDto(definition), ConcurrencyHeaders.ForRow(KeyId(definition.Key), definition.Version));

    public static FeatureDefinition ToFeature(RoomFeatureDefinition definition) =>
        new(definition.Key, definition.ValueType, definition.OptionsJson is null ? [] : JsonSerializer.Deserialize<string[]>(definition.OptionsJson) ?? [], definition.IsFilterable);

    public static FeatureDefinition ToFeature(RoomFeatureDto feature) =>
        new(feature.Key, feature.ValueType, feature.Options ?? [], feature.IsFilterable);

    public static RoomDto ToDto(Room room, string buildingCode, IReadOnlyList<Guid> parts, IReadOnlyList<Guid> wholes) =>
        new(
            room.Id,
            room.BuildingId,
            buildingCode,
            room.Number,
            room.Name,
            room.Floor,
            room.Capacity,
            room.RoomType,
            Parse(room.FeaturesJson),
            room.PriorityFacultyId,
            room.BookingPolicy,
            room.IsActive,
            room.EventsOnly,
            parts,
            wholes);

    /// <summary>
    /// The tag of a room: its row version and the rooms it is made of or part of. A change of parts does not touch the room's
    /// row, so the tag takes them in, and a client holding the room never misses one.
    /// </summary>
    public static string RoomTag(Guid id, uint version, IReadOnlyList<Guid> parts, IReadOnlyList<Guid> wholes) =>
        ConcurrencyHeaders.ForCollection(
            "room:" + id.ToString("N"),
            [("row", version), .. parts.Select(p => ("part:" + p.ToString("N"), 0u)), .. wholes.Select(w => ("whole:" + w.ToString("N"), 0u))]);

    public static RoomInfo ToInfo(Room room, string buildingCode, IReadOnlyList<Guid> parts, IReadOnlyList<Guid> wholes) =>
        new(ToDto(room, buildingCode, parts, wholes), RoomTag(room.Id, room.Version, parts, wholes));

    private static JsonElement? ParseOrNull(string? json) => json is null ? null : Parse(json);

    private static JsonElement Parse(string json) => JsonElement.Parse(json);
}
