using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Spaces.Public;
using Genesis.Contracts.Spaces;

namespace Genesis.Api.Modules.Spaces.Application;

/// <summary>
/// The sort keys of a room search and how they compare. The in-memory filter sorts and pages by them, and the SQL path
/// issues and reads its cursors with them, so a cursor from one path is valid on the other. A missing key (a virtual room's
/// capacity, a room without a name) sorts last; text compares ordinally, as the SQL does with the <c>C</c> collation.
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

    /// <summary>Orders two key lists of the same shape: a missing value after any present one, then by value.</summary>
    public static int Compare(IReadOnlyList<CursorKey> left, IReadOnlyList<CursorKey> right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        for (var i = 0; i < Math.Min(left.Count, right.Count); i++)
        {
            var (a, b) = (left[i], right[i]);
            var order = (a.Kind, b.Kind) switch
            {
                (CursorKind.Null, CursorKind.Null) => 0,
                (CursorKind.Null, _) => 1,
                (_, CursorKind.Null) => -1,
                (CursorKind.Number, _) => a.Number.CompareTo(b.Number),
                (CursorKind.Id, _) => string.CompareOrdinal(a.Id.ToString("N"), b.Id.ToString("N")),
                _ => string.CompareOrdinal(a.Text, b.Text),
            };
            if (order != 0)
            {
                return order;
            }
        }

        return left.Count.CompareTo(right.Count);
    }

    /// <summary>The cursor that follows <paramref name="last"/> under <paramref name="sort"/>.</summary>
    public static string CursorAfter(RoomDto last, RoomSort sort) => PageCursor.EncodeKeys(KeysOf(last, sort));
}
