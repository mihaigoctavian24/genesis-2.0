using System.Text.Json;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Contracts.Spaces;

namespace Genesis.Api.Modules.Spaces.Public;

/// <summary>A room with the entity tag its updates need.</summary>
/// <param name="Room">The room in its API form.</param>
/// <param name="ETag">The room's entity tag; it changes when the room row or its parts change.</param>
public sealed record RoomInfo(RoomDto Room, string ETag);

/// <summary>A building with the entity tag its updates need.</summary>
/// <param name="Building">The building in its API form.</param>
/// <param name="ETag">The building's entity tag.</param>
public sealed record BuildingInfo(BuildingDto Building, string ETag);

/// <summary>
/// The rooms and buildings for the other modules (P05 §6.1). The methods that take a scope work inside the caller's
/// transaction and row-level-security context, never open one of their own and never read the cache; the import and the
/// endpoints apply the same validators through them. Writes are not committed: the caller commits its unit of work.
/// </summary>
public interface IRoomService
{
    /// <summary>The room, or null when it does not exist.</summary>
    Task<RoomInfo?> GetAsync(IUnitOfWorkScope scope, Guid roomId, CancellationToken ct);

    /// <summary>The room with this number in the building with this code, or null.</summary>
    Task<RoomInfo?> FindByNaturalKeyAsync(IUnitOfWorkScope scope, string buildingCode, string number, CancellationToken ct);

    /// <summary>Creates a room after the same validation as <c>POST /rooms</c>.</summary>
    Task<SpacesResult<RoomInfo>> CreateAsync(IUnitOfWorkScope scope, RoomCreate create, CancellationToken ct);

    /// <summary>
    /// Changes a room after the same validation as <c>PATCH /rooms/{id}</c>. When <paramref name="precondition"/> is given it is
    /// called with the room's current entity tag and may refuse the change.
    /// </summary>
    Task<SpacesResult<RoomInfo>> UpdateAsync(
        IUnitOfWorkScope scope,
        Guid id,
        RoomPatch patch,
        CancellationToken ct,
        Func<string, SpacesFailure?>? precondition = null);

    /// <summary>Creates a building after the same validation as <c>POST /buildings</c>.</summary>
    Task<SpacesResult<BuildingInfo>> CreateBuildingAsync(IUnitOfWorkScope scope, BuildingCreate create, CancellationToken ct);

    /// <summary>The building with this code, or null.</summary>
    Task<BuildingInfo?> FindBuildingByCodeAsync(IUnitOfWorkScope scope, string code, CancellationToken ct);

    /// <summary>The identifiers among <paramref name="ids"/> that belong to a building; the rules that name buildings check theirs against it.</summary>
    Task<IReadOnlySet<Guid>> ExistingBuildingsAsync(IUnitOfWorkScope scope, IReadOnlyCollection<Guid> ids, CancellationToken ct);

    /// <summary>
    /// The largest capacity among the active, physical rooms that are not events-only and have one of <paramref name="roomTypes"/>;
    /// null when there is none. The bound the offering checks use for the size of a section.
    /// </summary>
    Task<int?> LargestEligibleCapacityAsync(IUnitOfWorkScope scope, IReadOnlyCollection<string> roomTypes, CancellationToken ct);

    /// <summary>
    /// Validates a set of required room features (a JSON object keyed by the room-feature catalog) in the caller's transaction and
    /// returns it as canonical JSON ready to store. A key the catalog does not have is 422 <c>spaces.room.unknown_feature</c>; any
    /// other value that does not fit is 422 <c>validation.failed</c>; the field errors are keyed <c>features.&lt;key&gt;</c>.
    /// </summary>
    Task<SpacesResult<string>> ValidateRequiredFeaturesAsync(IUnitOfWorkScope scope, JsonElement features, CancellationToken ct);

    /// <summary>Every active room, from the reference cache, in its own read-only unit of work.</summary>
    Task<IReadOnlyList<RoomInfo>> ListActiveAsync(CancellationToken ct);

    /// <summary>
    /// Checks the parameters of a room search against the room-feature catalog (from the reference cache): a feature the catalog
    /// does not have is 400 <c>spaces.room.unknown_feature</c>, any other value that does not fit is 400 <c>request.malformed</c>.
    /// </summary>
    Task<SpacesResult<RoomSearchCriteria>> ParseSearchAsync(RoomSearchQuery query, CancellationToken ct);

    /// <summary>
    /// Searches the rooms on the cached, unfiltered list, filtered in memory (D-44), for callers that hold no transaction of their own.
    /// </summary>
    Task<SpacesResult<RoomSearchPage>> SearchAsync(RoomSearchCriteria criteria, CancellationToken ct);

    /// <summary>
    /// Searches the rooms in SQL inside the caller's transaction, never reading the cache; same clauses, order and paging as the cached search.
    /// </summary>
    Task<SpacesResult<RoomSearchPage>> SearchAsync(IUnitOfWorkScope scope, RoomSearchCriteria criteria, CancellationToken ct);
}
