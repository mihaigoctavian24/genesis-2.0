using System.Text.Json;
using Genesis.Api.Infrastructure.Caching;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Audit.Public;
using Genesis.Api.Modules.Spaces.Domain;
using Genesis.Api.Modules.Spaces.Persistence;
using Genesis.Api.Modules.Spaces.Public;
using Genesis.Contracts.Spaces;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Spaces.Application;

/// <summary>
/// The room and building rules (<see cref="IRoomService"/>), run in the caller's transaction. It holds no unit of work and
/// commits nothing: the endpoints' services and the import open the scope and commit it, so both apply exactly these
/// validators. Writes register the cache invalidation to run after the caller commits.
/// </summary>
internal sealed class RoomService(ReferenceDataCache cache, SpacesRowsCache rows, IAuditWriter audit) : IRoomService
{
    private static readonly JsonElement EmptyFeatures = JsonElement.Parse("{}");

    /// <inheritdoc />
    public async Task<RoomInfo?> GetAsync(IUnitOfWorkScope scope, Guid roomId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        await using var db = scope.CreateDbContext<SpacesDbContext>();
        return await LoadInfoAsync(db, roomId, ct);
    }

    /// <inheritdoc />
    public async Task<RoomInfo?> FindByNaturalKeyAsync(IUnitOfWorkScope scope, string buildingCode, string number, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(buildingCode);
        ArgumentNullException.ThrowIfNull(number);

        await using var db = scope.CreateDbContext<SpacesDbContext>();
        var id = await db.Rooms.AsNoTracking()
            .Join(db.Buildings, r => r.BuildingId, b => b.Id, (room, building) => new { room.Id, room.Number, building.Code })
            .Where(x => x.Code == buildingCode && x.Number == number)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(ct);
        return id is { } found ? await LoadInfoAsync(db, found, ct) : null;
    }

    /// <inheritdoc />
    public async Task<SpacesResult<RoomInfo>> CreateAsync(IUnitOfWorkScope scope, RoomCreate create, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (create is null)
        {
            return SpacesValidation.InvalidResult<RoomInfo>(new() { ["body"] = ["A room definition is required."] }, "The room is not valid.");
        }

        var errors = new Dictionary<string, string[]>();
        var number = SpacesValidation.Required(create.Number, "number", SpacesValidation.MaxNumberLength, errors);
        var name = SpacesValidation.Optional(create.Name, "name", SpacesValidation.MaxNameLength, errors);
        CheckShape(create.RoomType, create.Floor, create.Capacity, create.BookingPolicy, create.PriorityFacultyId, errors);
        if (errors.Count > 0)
        {
            return SpacesValidation.InvalidResult<RoomInfo>(errors, "The room is not valid.");
        }

        await using var db = scope.CreateDbContext<SpacesDbContext>();
        try
        {
            var building = await db.Buildings.AsNoTracking().FirstOrDefaultAsync(b => b.Id == create.BuildingId, ct);
            if (building is null)
            {
                return SpacesValidation.InvalidResult<RoomInfo>(new() { ["buildingId"] = ["The building does not exist."] }, "The room is not valid.");
            }

            if (!building.IsActive)
            {
                return SpacesValidation.InvalidResult<RoomInfo>(new() { ["buildingId"] = ["The building is inactive."] }, "The room is not valid.");
            }

            var features = RoomFeatureValidator.Validate(
                create.Features ?? EmptyFeatures,
                await CatalogAsync(db, ct),
                isVirtual: create.RoomType == RoomTypes.Virtual);
            if (FeatureFailure(features) is { } featureFailure)
            {
                return SpacesResult.Failed<RoomInfo>(featureFailure);
            }

            var room = new Room(building.Id, number!, create.RoomType)
            {
                Name = name,
                Floor = (short)create.Floor,
                Capacity = create.Capacity,
                FeaturesJson = features.Json,
                PriorityFacultyId = create.PriorityFacultyId,
                BookingPolicy = create.BookingPolicy,
                EventsOnly = create.EventsOnly,
                CreatedBy = scope.Context.UserId,
            };
            db.Rooms.Add(room);
            await db.SaveChangesAsync(ct);
            cache.InvalidateAfterCommit(scope, ReferenceTags.Spaces);
            return SpacesResult.Success(SpacesViews.ToInfo(room, building.Code, [], []));
        }
        catch (Exception exception) when (exception is not OperationCanceledException && SpacesErrors.Translate<RoomInfo>(exception) is { } failure)
        {
            return failure;
        }
    }

    /// <inheritdoc />
    public async Task<SpacesResult<RoomInfo>> UpdateAsync(
        IUnitOfWorkScope scope,
        Guid id,
        RoomPatch patch,
        CancellationToken ct,
        Func<string, SpacesFailure?>? precondition = null)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<SpacesDbContext>();
        try
        {
            var room = await db.Rooms.FirstOrDefaultAsync(r => r.Id == id, ct);
            if (room is null)
            {
                return SpacesValidation.NotFound<RoomInfo>("room");
            }

            var buildingCode = await db.Buildings.AsNoTracking().Where(b => b.Id == room.BuildingId).Select(b => b.Code).FirstAsync(ct);
            var (parts, wholes) = await CompositionOfAsync(db, id, ct);
            var tag = SpacesViews.RoomTag(room.Id, room.Version, parts, wholes);
            if (precondition?.Invoke(tag) is { } refused)
            {
                return SpacesResult.Failed<RoomInfo>(refused);
            }

            if (patch is null)
            {
                return SpacesValidation.InvalidResult<RoomInfo>(new() { ["body"] = ["A change is required."] }, "The room is not valid.");
            }

            var errors = new Dictionary<string, string[]>();
            var number = patch.Number is null ? room.Number : SpacesValidation.Required(patch.Number, "number", SpacesValidation.MaxNumberLength, errors);
            var newType = patch.RoomType ?? room.RoomType;
            var newPolicy = patch.BookingPolicy ?? room.BookingPolicy;
            var newFaculty = patch.PriorityFacultyId ?? room.PriorityFacultyId;
            var newFloor = patch.Floor ?? room.Floor;
            var becomesVirtual = newType == RoomTypes.Virtual && !room.IsVirtual;
            var stopsBeingVirtual = newType != RoomTypes.Virtual && room.IsVirtual;
            var newCapacity = newType == RoomTypes.Virtual ? null : patch.Capacity ?? (stopsBeingVirtual ? null : room.Capacity);
            if (patch.Capacity is not null && newType == RoomTypes.Virtual)
            {
                errors["capacity"] = ["A virtual room has no capacity."];
            }

            CheckShape(newType, newFloor, newCapacity, newPolicy, newFaculty, errors);
            var name = patch.Name is null ? room.Name : SpacesValidation.Optional(patch.Name, "name", SpacesValidation.MaxNameLength, errors);
            if (errors.Count > 0)
            {
                return SpacesValidation.InvalidResult<RoomInfo>(errors, "The room is not valid.");
            }

            var isVirtual = newType == RoomTypes.Virtual;
            if (patch.Features is not null || becomesVirtual)
            {
                var candidate = patch.Features ?? ParseFeatures(room.FeaturesJson);
                var features = RoomFeatureValidator.Validate(candidate, await CatalogAsync(db, ct), isVirtual);
                if (FeatureFailure(features) is { } featureFailure)
                {
                    return SpacesResult.Failed<RoomInfo>(featureFailure);
                }

                room.FeaturesJson = features.Json;
            }

            if (await CompositionConflictAsync(db, room, isVirtual, newCapacity, parts, wholes, ct) is { } conflict)
            {
                return SpacesResult.Failed<RoomInfo>(
                    StatusCodes.Status422UnprocessableEntity, ErrorCodes.SpacesRoomCompositionInvalid, conflict);
            }

            var deactivates = patch.IsActive == false && room.IsActive;
            var lowersCapacity = newCapacity is { } wanted && room.Capacity is { } current && wanted < current;
            var retypes = newType != room.RoomType;
            if ((deactivates || lowersCapacity || retypes) && await HasPublishedOccurrencesAsync(db, id, ct))
            {
                return SpacesResult.Failed<RoomInfo>(
                    StatusCodes.Status409Conflict,
                    ErrorCodes.SpacesRoomHasPublishedOccurrences,
                    "A published timetable still uses the room from today on, so it cannot be deactivated, shrunk or given another type.");
            }

            room.Number = number!;
            room.Name = name;
            room.Floor = (short)newFloor;
            room.Capacity = newCapacity;
            room.RoomType = newType;
            room.PriorityFacultyId = newFaculty;
            room.BookingPolicy = newPolicy;
            room.IsActive = patch.IsActive ?? room.IsActive;
            room.EventsOnly = patch.EventsOnly ?? room.EventsOnly;

            await db.SaveChangesAsync(ct);
            cache.InvalidateAfterCommit(scope, ReferenceTags.Spaces);
            return SpacesResult.Success(SpacesViews.ToInfo(room, buildingCode, parts, wholes));
        }
        catch (DbUpdateConcurrencyException)
        {
            return await StaleAsync(db, id, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException && SpacesErrors.Translate<RoomInfo>(exception) is { } failure)
        {
            return failure;
        }
    }

    /// <summary>
    /// Replaces the parts of a divisible room by <paramref name="partRoomIds"/> (D-12). The change is written to the audit trail
    /// as one event under the whole room. Not part of the port: only the endpoint changes compositions.
    /// </summary>
    public async Task<SpacesResult<RoomInfo>> SetCompositionAsync(
        IUnitOfWorkScope scope,
        Guid id,
        IReadOnlyList<Guid> partRoomIds,
        CancellationToken ct,
        Func<string, SpacesFailure?>? precondition = null)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(partRoomIds);

        await using var db = scope.CreateDbContext<SpacesDbContext>();
        try
        {
            var room = await db.Rooms.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
            if (room is null)
            {
                return SpacesValidation.NotFound<RoomInfo>("room");
            }

            var existing = await db.RoomCompositions.Where(c => c.WholeRoomId == id).ToListAsync(ct);
            var (parts, wholes) = await CompositionOfAsync(db, id, ct);
            if (precondition?.Invoke(SpacesViews.RoomTag(room.Id, room.Version, parts, wholes)) is { } refused)
            {
                return SpacesResult.Failed<RoomInfo>(refused);
            }

            var shapes = await ShapesAsync(db, [id, .. partRoomIds], ct);
            var whole = shapes.GetValueOrDefault(id)!;
            var members = partRoomIds.Where(shapes.ContainsKey).Select(p => shapes[p]).ToList();
            if (CompositionRules.FirstViolation(whole, members, partRoomIds) is { } violation)
            {
                return SpacesResult.Failed<RoomInfo>(
                    StatusCodes.Status422UnprocessableEntity, ErrorCodes.SpacesRoomCompositionInvalid, violation);
            }

            var wanted = partRoomIds.ToHashSet();
            var before = existing.Select(c => c.PartRoomId).Order().ToList();
            db.RoomCompositions.RemoveRange(existing.Where(c => !wanted.Contains(c.PartRoomId)));
            foreach (var part in wanted.Except(existing.Select(c => c.PartRoomId)))
            {
                db.RoomCompositions.Add(new RoomComposition(id, part) { CreatedBy = scope.Context.UserId });
            }

            await db.SaveChangesAsync(ct);

            var after = wanted.Order().ToList();
            if (!before.SequenceEqual(after))
            {
                await audit.WriteAsync(
                    scope,
                    new AuditEntry(
                        "update",
                        "room_composition",
                        id,
                        Diff: JsonSerializer.SerializeToDocument(new Dictionary<string, object> { ["part_room_ids"] = new { old = before, @new = after } })),
                    ct);
            }

            cache.InvalidateAfterCommit(scope, ReferenceTags.Spaces);
            var buildingCode = await db.Buildings.AsNoTracking().Where(b => b.Id == room.BuildingId).Select(b => b.Code).FirstAsync(ct);
            return SpacesResult.Success(SpacesViews.ToInfo(room, buildingCode, after, wholes));
        }
        catch (DbUpdateConcurrencyException)
        {
            return await StaleAsync(db, id, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException && SpacesErrors.Translate<RoomInfo>(exception) is { } failure)
        {
            return failure;
        }
    }

    /// <inheritdoc />
    public async Task<SpacesResult<BuildingInfo>> CreateBuildingAsync(IUnitOfWorkScope scope, BuildingCreate create, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (create is null)
        {
            return SpacesValidation.InvalidResult<BuildingInfo>(new() { ["body"] = ["A building definition is required."] }, "The building is not valid.");
        }

        var errors = new Dictionary<string, string[]>();
        var code = create.Code?.Trim();
        if (!Building.IsValidCode(code))
        {
            errors["code"] = [$"A code has 1 to {Building.MaxCodeLength} characters from A-Z, 0-9, _ and -, starting with a letter or digit."];
        }

        var name = SpacesValidation.Required(create.Name, "name", SpacesValidation.MaxNameLength, errors);
        var address = SpacesValidation.Optional(create.Address, "address", SpacesValidation.MaxAddressLength, errors);
        var geo = SpacesValidation.Geo(create.Geo, errors);
        if (errors.Count > 0)
        {
            return SpacesValidation.InvalidResult<BuildingInfo>(errors, "The building is not valid.");
        }

        await using var db = scope.CreateDbContext<SpacesDbContext>();
        try
        {
            var building = new Building(code!, name!, address, geo) { CreatedBy = scope.Context.UserId };
            db.Buildings.Add(building);
            await db.SaveChangesAsync(ct);
            cache.InvalidateAfterCommit(scope, ReferenceTags.Spaces);
            return SpacesResult.Success(SpacesViews.ToInfo(building));
        }
        catch (Exception exception) when (exception is not OperationCanceledException && SpacesErrors.Translate<BuildingInfo>(exception) is { } failure)
        {
            return failure;
        }
    }

    /// <inheritdoc />
    public async Task<BuildingInfo?> FindBuildingByCodeAsync(IUnitOfWorkScope scope, string code, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(code);

        await using var db = scope.CreateDbContext<SpacesDbContext>();
        var building = await db.Buildings.AsNoTracking().FirstOrDefaultAsync(b => b.Code == code, ct);
        return building is null ? null : SpacesViews.ToInfo(building);
    }

    /// <inheritdoc />
    public async Task<IReadOnlySet<Guid>> ExistingBuildingsAsync(IUnitOfWorkScope scope, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(ids);

        var wanted = ids.ToArray();
        await using var db = scope.CreateDbContext<SpacesDbContext>();
        return (await db.Buildings.AsNoTracking().Where(b => wanted.Contains(b.Id)).Select(b => b.Id).ToListAsync(ct)).ToHashSet();
    }

    /// <inheritdoc />
    public async Task<int?> LargestEligibleCapacityAsync(IUnitOfWorkScope scope, IReadOnlyCollection<string> roomTypes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(roomTypes);

        var types = roomTypes.ToArray();
        await using var db = scope.CreateDbContext<SpacesDbContext>();
        return await db.Rooms.AsNoTracking()
            .Where(r => r.IsActive && !r.EventsOnly && r.Capacity != null && types.Contains(r.RoomType))
            .MaxAsync(r => r.Capacity, ct);
    }

    /// <inheritdoc />
    public async Task<SpacesResult<string>> ValidateRequiredFeaturesAsync(IUnitOfWorkScope scope, JsonElement features, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<SpacesDbContext>();
        var validation = RoomFeatureValidator.Validate(features, await CatalogAsync(db, ct), isVirtual: false);
        return FeatureFailure(validation) is { } failure
            ? SpacesResult.Failed<string>(failure.Status, failure.Code, failure.Detail, failure.Errors)
            : SpacesResult.Success(validation.Json);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RoomInfo>> ListActiveAsync(CancellationToken ct) =>
        [.. (await rows.RoomsAsync(ct)).Where(r => r.Room.IsActive)];

    /// <inheritdoc />
    public async Task<SpacesResult<RoomSearchCriteria>> ParseSearchAsync(RoomSearchQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var catalog = (await rows.FeaturesAsync(ct)).ToDictionary(f => f.Feature.Key, f => SpacesViews.ToFeature(f.Feature), StringComparer.Ordinal);
        return RoomSearchParser.Parse(query, catalog);
    }

    /// <inheritdoc />
    public async Task<SpacesResult<RoomSearchPage>> SearchAsync(RoomSearchCriteria criteria, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        return RoomFilter.Search(await rows.RoomsAsync(ct), criteria);
    }

    /// <inheritdoc />
    public Task<SpacesResult<RoomSearchPage>> SearchAsync(IUnitOfWorkScope scope, RoomSearchCriteria criteria, CancellationToken ct) =>
        RoomSearch.SearchAsync(scope, criteria, ct);

    private static void CheckShape(string roomType, int floor, int? capacity, string bookingPolicy, Guid? priorityFacultyId, Dictionary<string, string[]> errors)
    {
        if (!RoomTypes.All.Contains(roomType))
        {
            errors["roomType"] = ["The type must be one of: " + string.Join(", ", RoomTypes.All) + "."];
        }
        else if (roomType == RoomTypes.Virtual)
        {
            if (capacity is not null)
            {
                errors["capacity"] = ["A virtual room has no capacity."];
            }
        }
        else if (capacity is not > 0 or > SpacesValidation.MaxCapacity)
        {
            errors["capacity"] = [$"A physical room needs a capacity of 1 to {SpacesValidation.MaxCapacity}."];
        }

        if (floor is < SpacesValidation.MinFloor or > SpacesValidation.MaxFloor)
        {
            errors["floor"] = [$"The floor is between {SpacesValidation.MinFloor} and {SpacesValidation.MaxFloor}."];
        }

        if (!BookingPolicies.All.Contains(bookingPolicy))
        {
            errors["bookingPolicy"] = ["The policy must be one of: " + string.Join(", ", BookingPolicies.All) + "."];
        }
        else if (bookingPolicy != BookingPolicies.Open && priorityFacultyId is null)
        {
            errors["priorityFacultyId"] = ["A priority or restricted room needs a priority faculty."];
        }
    }

    private static SpacesFailure? FeatureFailure(FeatureValidation validation)
    {
        if (validation.IsValid)
        {
            return null;
        }

        var errors = validation.Issues
            .GroupBy(i => i.Key.Length == 0 ? "features" : "features." + i.Key, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => g.Select(i => i.Suggestions is { Count: > 0 } ? $"{i.Message} Did you mean: {string.Join(", ", i.Suggestions)}?" : i.Message).ToArray(),
                StringComparer.Ordinal);
        var unknown = validation.Issues.Any(i => i.Unknown);
        return new SpacesFailure(
            StatusCodes.Status422UnprocessableEntity,
            unknown ? ErrorCodes.SpacesRoomUnknownFeature : ErrorCodes.ValidationFailed,
            unknown ? "A feature is not in the room-feature catalog." : "The room's features are not valid.",
            errors);
    }

    private static JsonElement ParseFeatures(string json) => JsonElement.Parse(json);

    private static async Task<List<FeatureDefinition>> CatalogAsync(SpacesDbContext db, CancellationToken ct) =>
        [.. (await db.RoomFeatureDefinitions.AsNoTracking().ToListAsync(ct)).Select(SpacesViews.ToFeature)];

    private static async Task<RoomInfo?> LoadInfoAsync(SpacesDbContext db, Guid id, CancellationToken ct)
    {
        var found = await db.Rooms.AsNoTracking()
            .Where(r => r.Id == id)
            .Join(db.Buildings, r => r.BuildingId, b => b.Id, (room, building) => new { Room = room, building.Code })
            .FirstOrDefaultAsync(ct);
        if (found is null)
        {
            return null;
        }

        var (parts, wholes) = await CompositionOfAsync(db, id, ct);
        return SpacesViews.ToInfo(found.Room, found.Code, parts, wholes);
    }

    private static async Task<(List<Guid> Parts, List<Guid> Wholes)> CompositionOfAsync(SpacesDbContext db, Guid id, CancellationToken ct)
    {
        var parts = await db.RoomCompositions.AsNoTracking().Where(c => c.WholeRoomId == id).Select(c => c.PartRoomId).ToListAsync(ct);
        var wholes = await db.RoomCompositions.AsNoTracking().Where(c => c.PartRoomId == id).Select(c => c.WholeRoomId).ToListAsync(ct);
        parts.Sort();
        wholes.Sort();
        return (parts, wholes);
    }

    private static async Task<Dictionary<Guid, RoomShape>> ShapesAsync(SpacesDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var wanted = ids.Distinct().ToArray();
        var rooms = await db.Rooms.AsNoTracking().Where(r => wanted.Contains(r.Id)).ToListAsync(ct);
        var links = await db.RoomCompositions.AsNoTracking().Where(c => wanted.Contains(c.WholeRoomId) || wanted.Contains(c.PartRoomId)).ToListAsync(ct);
        var wholes = links.Select(c => c.WholeRoomId).ToHashSet();
        var parts = links.Select(c => c.PartRoomId).ToHashSet();
        return rooms.ToDictionary(r => r.Id, r => new RoomShape(r.Id, r.BuildingId, r.IsActive, r.IsVirtual, r.Capacity, wholes.Contains(r.Id), parts.Contains(r.Id)));
    }

    // A change to a room that is, or becomes, inconsistent with its place in a composition is refused by the same rules that
    // built the composition: a room with parts or a whole stays physical, a whole seats at least as many as its largest part.
    private static async Task<string?> CompositionConflictAsync(
        SpacesDbContext db, Room room, bool isVirtual, int? newCapacity, List<Guid> parts, List<Guid> wholes, CancellationToken ct)
    {
        if (parts.Count == 0 && wholes.Count == 0)
        {
            return null;
        }

        if (isVirtual)
        {
            return "A room that is divided or is a part of another room cannot be virtual.";
        }

        if (newCapacity == room.Capacity)
        {
            return null;
        }

        var partCapacity = parts.Count == 0
            ? null
            : await db.Rooms.AsNoTracking().Where(r => parts.Contains(r.Id)).MaxAsync(r => r.Capacity, ct);
        if (partCapacity > newCapacity)
        {
            return "A divided room cannot seat fewer than its largest part.";
        }

        var wholeCapacity = wholes.Count == 0
            ? null
            : await db.Rooms.AsNoTracking().Where(r => wholes.Contains(r.Id)).MinAsync(r => r.Capacity, ct);
        return newCapacity > wholeCapacity ? "A part cannot seat more than the room it is a part of." : null;
    }

    private static Task<bool> HasPublishedOccurrencesAsync(SpacesDbContext db, Guid id, CancellationToken ct) =>
        db.Database.SqlQuery<bool>($"SELECT genesis.room_has_published_occurrences({id}) AS \"Value\"").SingleAsync(ct);

    // Another request changed the row between the load and the save; its committed version is visible to a new statement
    // (read committed), so the 412 carries the current tag like every other refused precondition.
    private static async Task<SpacesResult<RoomInfo>> StaleAsync(SpacesDbContext db, Guid id, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var current = await LoadInfoAsync(db, id, ct);
        return SpacesResult.Failed<RoomInfo>(new SpacesFailure(
            StatusCodes.Status412PreconditionFailed,
            ErrorCodes.PreconditionFailed,
            "The resource changed since it was read; fetch it again and retry.",
            CurrentETag: current?.ETag));
    }
}
