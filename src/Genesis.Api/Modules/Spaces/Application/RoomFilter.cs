using System.Text.Json;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Spaces.Domain;
using Genesis.Api.Modules.Spaces.Public;
using Genesis.Contracts.Spaces;

namespace Genesis.Api.Modules.Spaces.Application;

/// <summary>
/// The room search over the cached, unfiltered room list (D-44): the same clauses, order and paging as the SQL path of
/// <see cref="RoomSearch"/>, in memory. Pure: it reads nothing but its arguments.
/// </summary>
internal static class RoomFilter
{
    /// <summary>True when <paramref name="room"/> satisfies every clause of <paramref name="criteria"/>.</summary>
    public static bool Matches(RoomDto room, RoomSearchCriteria criteria)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(criteria);

        return (criteria.Active is not { } active || room.IsActive == active)
            && PurposeMatches(room, criteria.Purpose)
            && TypeMatches(room, criteria)
            && BuildingMatches(room, criteria)
            && (criteria.Floor is not { } floor || room.Floor == floor)
            && (criteria.MinCapacity is not { } minimum || room.Capacity is null || room.Capacity >= minimum)
            && (criteria.Text is not { } text || (room.Number + " " + room.Name).Contains(text, StringComparison.OrdinalIgnoreCase))
            && criteria.Features.All(clause => FeatureMatches(room.Features, clause));
    }

    /// <summary>
    /// One page of <paramref name="rooms"/> matching <paramref name="criteria"/>, in the order of <see cref="RoomSearchCriteria.Sort"/>;
    /// a cursor that does not belong to that sort is a 400.
    /// </summary>
    public static SpacesResult<RoomSearchPage> Search(IReadOnlyList<RoomInfo> rooms, RoomSearchCriteria criteria)
    {
        ArgumentNullException.ThrowIfNull(rooms);
        ArgumentNullException.ThrowIfNull(criteria);

        IReadOnlyList<CursorKey>? after = null;
        if (criteria.Cursor is not null)
        {
            if (!PageCursor.TryDecodeKeys(criteria.Cursor, out var keys) || !RoomOrder.IsCursorOf(criteria.Sort, keys))
            {
                return RoomSearchParser.BadCursor();
            }

            after = keys;
        }

        var ordered = rooms
            .Where(room => Matches(room.Room, criteria))
            .Select(room => (Room: room, Keys: RoomOrder.KeysOf(room.Room, criteria.Sort)))
            .Where(item => after is null || RoomOrder.Compare(item.Keys, after) > 0)
            .OrderBy(item => item.Keys, KeyComparer.Instance)
            .Select(item => item.Room);
        return SpacesResult.Success(Page(ordered, criteria));
    }

    /// <summary>The first <see cref="RoomSearchCriteria.Limit"/> rooms of <paramref name="ordered"/>, with the cursor of the next page when more follow.</summary>
    public static RoomSearchPage Page(IEnumerable<RoomInfo> ordered, RoomSearchCriteria criteria)
    {
        ArgumentNullException.ThrowIfNull(ordered);
        ArgumentNullException.ThrowIfNull(criteria);

        if (criteria.Limit is not { } limit)
        {
            return new RoomSearchPage([.. ordered], null, false);
        }

        var window = ordered.Take(limit + 1).ToList();
        var more = window.Count > limit;
        var items = more ? window[..limit] : window;
        return new RoomSearchPage(items, more ? RoomOrder.CursorAfter(items[^1].Room, criteria.Sort) : null, more);
    }

    private static bool PurposeMatches(RoomDto room, RoomPurpose purpose) => purpose switch
    {
        RoomPurpose.Planning => !room.EventsOnly,
        RoomPurpose.Events => room.EventsOnly,
        _ => true,
    };

    private static bool TypeMatches(RoomDto room, RoomSearchCriteria criteria)
    {
        var isVirtual = room.RoomType == RoomTypes.Virtual;
        if (criteria.Types.Count == 0)
        {
            return !isVirtual || criteria.IncludeVirtual;
        }

        return criteria.Types.Contains(room.RoomType, StringComparer.Ordinal) || (isVirtual && criteria.IncludeVirtual);
    }

    private static bool BuildingMatches(RoomDto room, RoomSearchCriteria criteria) =>
        (criteria.BuildingIds.Count == 0 && criteria.BuildingCodes.Count == 0)
        || criteria.BuildingIds.Contains(room.BuildingId)
        || criteria.BuildingCodes.Contains(room.BuildingCode, StringComparer.Ordinal);

    private static bool FeatureMatches(JsonElement features, FeatureClause clause)
    {
        if (features.ValueKind != JsonValueKind.Object || !features.TryGetProperty(clause.Key, out var value))
        {
            return false;
        }

        switch (clause.Comparison)
        {
            case FeatureComparison.IsTrue:
                return value.ValueKind == JsonValueKind.True;
            case FeatureComparison.ValueEquals:
                return value.ValueKind == JsonValueKind.String && string.Equals(value.GetString(), clause.Value, StringComparison.Ordinal);
            default:
                if (value.ValueKind != JsonValueKind.Number || !value.TryGetDecimal(out var number))
                {
                    return false;
                }

                var operand = clause.Number.GetValueOrDefault();
                return clause.Comparison switch
                {
                    FeatureComparison.AtLeast => number >= operand,
                    FeatureComparison.AtMost => number <= operand,
                    _ => number == operand,
                };
        }
    }

    private sealed class KeyComparer : IComparer<CursorKey[]>
    {
        public static readonly KeyComparer Instance = new();

        public int Compare(CursorKey[]? x, CursorKey[]? y) => RoomOrder.Compare(x!, y!);
    }
}
