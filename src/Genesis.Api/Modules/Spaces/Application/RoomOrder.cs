using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Spaces.Public;
using Genesis.Contracts.Spaces;

namespace Genesis.Api.Modules.Spaces.Application;

/// <summary>
/// The sort keys of a room search, which its cursors carry. The SQL of <see cref="RoomSearch"/> orders by the same keys and is
/// the only place they are compared (text with the <c>C</c> collation), so the order of the pages and the cursors never differ
/// between two implementations. A missing key (a virtual room's capacity, a room without a name) sorts last.
/// </summary>
internal static class RoomOrder
{
    /// <summary>The keys of <paramref name="room"/> under <paramref name="sort"/>; the last is always the identifier.</summary>
    public static CursorKey[] KeysOf(RoomDto room, RoomSort sort)
    {
        ArgumentNullException.ThrowIfNull(room);
        return sort switch
        {
            RoomSort.CapacityFit => [CursorKey.OfNumber(room.Capacity), CursorKey.OfText(room.BuildingCode), CursorKey.OfText(room.Number), CursorKey.OfId(room.Id)],
            RoomSort.Number => [CursorKey.OfText(room.BuildingCode), CursorKey.OfText(room.Number), CursorKey.OfId(room.Id)],
            _ => [room.Name is null ? CursorKey.None : CursorKey.OfText(room.Name), CursorKey.OfText(room.BuildingCode), CursorKey.OfText(room.Number), CursorKey.OfId(room.Id)],
        };
    }

    /// <summary>True when <paramref name="keys"/> has the shape of a cursor issued for <paramref name="sort"/>.</summary>
    public static bool IsCursorOf(RoomSort sort, IReadOnlyList<CursorKey> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        return sort switch
        {
            RoomSort.CapacityFit => keys is [{ Kind: CursorKind.Number or CursorKind.Null }, { Kind: CursorKind.Text }, { Kind: CursorKind.Text }, { Kind: CursorKind.Id }],
            RoomSort.Number => keys is [{ Kind: CursorKind.Text }, { Kind: CursorKind.Text }, { Kind: CursorKind.Id }],
            _ => keys is [{ Kind: CursorKind.Text or CursorKind.Null }, { Kind: CursorKind.Text }, { Kind: CursorKind.Text }, { Kind: CursorKind.Id }],
        };
    }

    /// <summary>The cursor that follows <paramref name="last"/> under <paramref name="sort"/>.</summary>
    public static string CursorAfter(RoomDto last, RoomSort sort) => PageCursor.EncodeKeys(KeysOf(last, sort));
}
