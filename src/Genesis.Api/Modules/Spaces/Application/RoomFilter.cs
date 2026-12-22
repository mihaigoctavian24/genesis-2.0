using Genesis.Api.Modules.Spaces.Public;

namespace Genesis.Api.Modules.Spaces.Application;

/// <summary>
/// The paging of a room search: the SQL of <see cref="RoomSearch"/> filters and orders the rooms (D-08) and reads one room more
/// than the page holds; this cuts the page and issues the cursor of the next one. Pure: it reads nothing but its arguments.
/// </summary>
internal static class RoomFilter
{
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
}
