using Genesis.Api.Infrastructure.Caching;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Spaces.Persistence;
using Genesis.Api.Modules.Spaces.Public;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Spaces.Application;

/// <summary>
/// The cached reads of the Spaces reference data (D-44): the buildings and the room-feature catalog, each under the
/// <c>ref:spaces</c> tag. The rooms are not cached: they are searched and read in SQL (D-08), which filters on the indexes and
/// always answers with the committed rows. A loader runs in a read-only unit of work of its own; the Spaces tables let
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

    // A cached value is a reference type, so each list is wrapped.
    internal sealed record BuildingRows(IReadOnlyList<BuildingInfo> Items);

    internal sealed record FeatureRows(IReadOnlyList<RoomFeatureView> Items);
}
