using Genesis.Api.Infrastructure.Caching;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Spaces.Persistence;
using Genesis.Api.Modules.Spaces.Public;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Spaces.Application;

/// <summary>
/// The cached reads of the Spaces reference data (D-44): the buildings, the room-feature catalog and every room with its
/// parts, each under the <c>ref:spaces</c> tag. A loader runs in a read-only unit of work of its own; the Spaces tables let
/// every caller read every row, so the content is the same for everyone. Every Spaces write invalidates the tag after its
/// commit.
/// </summary>
internal sealed class SpacesRowsCache(ReferenceDataCache cache, SpacesReadScope readScope)
{
    private static readonly string[] Tags = [ReferenceTags.Spaces];

    /// <summary>Every building by code, each with its entity tag.</summary>
    public async Task<IReadOnlyList<BuildingInfo>> BuildingsAsync(CancellationToken ct) =>
        (await cache.GetAsync<BuildingRows>(
            "ref:spaces:buildings",
            Tags,
            async token => await readScope.ReadAsync(LoadBuildingsAsync, token),
            ct))!.Items;

    /// <summary>The room-feature catalog by sort order, each entry with its entity tag.</summary>
    public async Task<IReadOnlyList<RoomFeatureView>> FeaturesAsync(CancellationToken ct) =>
        (await cache.GetAsync<FeatureRows>(
            "ref:spaces:features",
            Tags,
            async token => await readScope.ReadAsync(LoadFeaturesAsync, token),
            ct))!.Items;

    /// <summary>Every room by building code and number, each with its parts and entity tag.</summary>
    public async Task<IReadOnlyList<RoomInfo>> RoomsAsync(CancellationToken ct) =>
        (await cache.GetAsync<RoomRows>(
            "ref:spaces:rooms",
            Tags,
            async token => await readScope.ReadAsync(LoadRoomsAsync, token),
            ct))!.Items;

    /// <summary>One room, or null when it does not exist. An absent room is not cached: the list it is found in is.</summary>
    public async Task<RoomInfo?> RoomAsync(Guid id, CancellationToken ct) =>
        (await RoomsAsync(ct)).FirstOrDefault(r => r.Room.Id == id);

    private static async Task<BuildingRows> LoadBuildingsAsync(IUnitOfWorkScope scope)
    {
        await using var db = scope.CreateDbContext<SpacesDbContext>();

        var rows = await db.Buildings.AsNoTracking().OrderBy(b => b.Code).ToListAsync();
        return new BuildingRows([.. rows.Select(SpacesViews.ToInfo)]);
    }

    private static async Task<FeatureRows> LoadFeaturesAsync(IUnitOfWorkScope scope)
    {
        await using var db = scope.CreateDbContext<SpacesDbContext>();

        var rows = await db.RoomFeatureDefinitions.AsNoTracking().OrderBy(f => f.SortOrder).ThenBy(f => f.Key).ToListAsync();
        return new FeatureRows([.. rows.Select(SpacesViews.ToView)]);
    }

    private static async Task<RoomRows> LoadRoomsAsync(IUnitOfWorkScope scope)
    {
        await using var db = scope.CreateDbContext<SpacesDbContext>();

        var rooms = await db.Rooms.AsNoTracking()
            .Join(db.Buildings, r => r.BuildingId, b => b.Id, (room, building) => new { Room = room, building.Code })
            .OrderBy(x => x.Code)
            .ThenBy(x => x.Room.Number)
            .ToListAsync();
        var compositions = await db.RoomCompositions.AsNoTracking().ToListAsync();
        var partsOf = compositions.ToLookup(c => c.WholeRoomId, c => c.PartRoomId);
        var wholesOf = compositions.ToLookup(c => c.PartRoomId, c => c.WholeRoomId);

        return new RoomRows(
        [
            .. rooms.Select(x => SpacesViews.ToInfo(x.Room, x.Code, [.. partsOf[x.Room.Id].Order()], [.. wholesOf[x.Room.Id].Order()])),
        ]);
    }

    // A cached value is a reference type, so each list is wrapped.
    internal sealed record BuildingRows(IReadOnlyList<BuildingInfo> Items);

    internal sealed record FeatureRows(IReadOnlyList<RoomFeatureView> Items);

    internal sealed record RoomRows(IReadOnlyList<RoomInfo> Items);
}
