using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Caching;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Spaces.Persistence;
using Genesis.Api.Modules.Spaces.Public;
using Genesis.Contracts.Spaces;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Spaces.Application;

/// <summary>
/// The buildings (D-06): everyone signed in reads them, the general secretariat and administrators create and change them.
/// A building is deactivated, never deleted, and only once none of its rooms is active; its code never changes.
/// </summary>
internal sealed class Buildings(
    IUnitOfWork unitOfWork,
    ICallerContext caller,
    ReferenceDataCache cache,
    SpacesRowsCache rows,
    RoomService roomService)
{
    /// <summary>Every building by code, with the entity tag of the collection.</summary>
    public async Task<SpacesResult<BuildingsView>> ListAsync(CancellationToken ct)
    {
        var buildings = await rows.BuildingsAsync(ct);
        return SpacesResult.Success(new BuildingsView(
            [.. buildings.Select(b => b.Building)],
            SpacesViews.CollectionTag("buildings", buildings.Select(b => b.ETag))));
    }

    /// <summary>Creates a building; a code already taken is 409, an invalid definition 422 with the field errors.</summary>
    public async Task<SpacesResult<BuildingInfo>> CreateAsync(BuildingCreate? body, CancellationToken ct)
    {
        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        var result = await roomService.CreateBuildingAsync(scope, body!, ct);
        if (result.IsSuccess)
        {
            await scope.CommitAsync(ct);
        }

        return result;
    }

    /// <summary>
    /// Changes the given members of a building. Needs the row's entity tag in <c>If-Match</c> (428 absent, 412 stale, also when
    /// another request changed the row in between).
    /// </summary>
    public async Task<SpacesResult<BuildingInfo>> PatchAsync(Guid id, BuildingPatch? patch, HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await using var db = scope.CreateDbContext<SpacesDbContext>();
        try
        {
            // A deactivation locks the building first: a room created or reactivated in it at the same time takes a share lock
            // on the building, so one of the two waits and sees the other.
            if (patch?.IsActive == false)
            {
                await db.Database.ExecuteSqlAsync(
                    $"SELECT 1 FROM (SELECT id FROM genesis.building WHERE id = {id} FOR NO KEY UPDATE) AS locked", ct);
            }

            var building = await db.Buildings.FirstOrDefaultAsync(b => b.Id == id, ct);
            if (building is null)
            {
                return SpacesValidation.NotFound<BuildingInfo>("building");
            }

            // The list only carries the tag of the collection, so that one is accepted as well as the row's own.
            if (await SpacesPreconditions.CheckRowOrCollectionAsync(
                    request,
                    SpacesViews.ToInfo(building).ETag,
                    async () => SpacesViews.CollectionTag(
                        "buildings",
                        (await db.Buildings.AsNoTracking().ToListAsync(ct)).Select(b => SpacesViews.ToInfo(b).ETag))) is { } refused)
            {
                return SpacesResult.Failed<BuildingInfo>(refused);
            }

            if (patch is null)
            {
                return SpacesValidation.InvalidResult<BuildingInfo>(new() { ["body"] = ["A change is required."] }, "The building is not valid.");
            }

            var errors = new Dictionary<string, string[]>();
            var name = patch.Name is null ? building.Name : SpacesValidation.Required(patch.Name, "name", SpacesValidation.MaxNameLength, errors);
            var address = patch.Address is null ? building.Address : SpacesValidation.Optional(patch.Address, "address", SpacesValidation.MaxAddressLength, errors);
            var geo = patch.Geo is null ? building.GeoJson : SpacesValidation.Geo(patch.Geo, errors);
            if (errors.Count > 0)
            {
                return SpacesValidation.InvalidResult<BuildingInfo>(errors, "The building is not valid.");
            }

            // Retiring a building does not retire its rooms behind their own published-use guard (D-11): they are deactivated
            // first, one by one, and the building after them.
            if (patch.IsActive == false && building.IsActive && await db.Rooms.AsNoTracking().AnyAsync(r => r.BuildingId == id && r.IsActive, ct))
            {
                return SpacesResult.Failed<BuildingInfo>(
                    StatusCodes.Status409Conflict,
                    Infrastructure.ProblemDetails.ErrorCodes.SpacesBuildingHasActiveRooms,
                    "The building still has active rooms; deactivate them first.");
            }

            building.Name = name!;
            building.Address = address;
            building.IsActive = patch.IsActive ?? building.IsActive;
            if (patch.Geo is not null && !JsonEqual(building.GeoJson, geo))
            {
                building.GeoJson = geo;
            }

            await db.SaveChangesAsync(ct);
            cache.InvalidateAfterCommit(scope, ReferenceTags.Spaces);
            await scope.CommitAsync(ct);
            return SpacesResult.Success(SpacesViews.ToInfo(building));
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request changed the row between the load and the save.
            db.ChangeTracker.Clear();
            var current = await db.Buildings.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);
            return SpacesResult.Failed<BuildingInfo>(new SpacesFailure(
                StatusCodes.Status412PreconditionFailed,
                Infrastructure.ProblemDetails.ErrorCodes.PreconditionFailed,
                "The resource changed since it was read; fetch it again and retry.",
                CurrentETag: current is null ? null : SpacesViews.ToInfo(current).ETag));
        }
        catch (Exception exception) when (exception is not OperationCanceledException && SpacesErrors.Translate<BuildingInfo>(exception) is { } failure)
        {
            return failure;
        }
    }

    // jsonb normalises whitespace, so the stored text is compared by content: restating the same location writes nothing.
    private static bool JsonEqual(string? stored, string? wanted) =>
        stored is not null && wanted is not null && System.Text.Json.Nodes.JsonNode.DeepEquals(
            System.Text.Json.Nodes.JsonNode.Parse(stored), System.Text.Json.Nodes.JsonNode.Parse(wanted));
}
