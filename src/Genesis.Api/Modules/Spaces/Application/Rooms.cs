using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Spaces.Public;
using Genesis.Contracts.Spaces;

namespace Genesis.Api.Modules.Spaces.Application;

/// <summary>
/// The rooms behind the endpoints (D-06): each write opens its own unit of work and hands the rules to
/// <see cref="RoomService"/>, so the API and the import apply the same ones. A room is deactivated, never deleted.
/// </summary>
internal sealed class Rooms(IUnitOfWork unitOfWork, ICallerContext caller, RoomService roomService, SpacesRowsCache rows)
{
    /// <summary>One room with its entity tag, or 404.</summary>
    public async Task<SpacesResult<RoomInfo>> GetAsync(Guid id, CancellationToken ct)
    {
        var room = await rows.RoomAsync(id, ct);
        return room is null ? SpacesValidation.NotFound<RoomInfo>("room") : SpacesResult.Success(room);
    }

    /// <summary>Creates a room; a number already used in the building is 409, an invalid definition 422 with the field errors.</summary>
    public Task<SpacesResult<RoomInfo>> CreateAsync(RoomCreate? body, CancellationToken ct) =>
        WriteAsync((scope, token) => roomService.CreateAsync(scope, body!, token), ct);

    /// <summary>
    /// Changes the given members of a room. Needs the room's entity tag in <c>If-Match</c> (428 absent, 412 stale). Deactivating
    /// the room, lowering its capacity or changing its type while a published timetable uses it is 409.
    /// </summary>
    public Task<SpacesResult<RoomInfo>> PatchAsync(Guid id, RoomPatch? patch, HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return WriteAsync(
            (scope, token) => roomService.UpdateAsync(scope, id, patch!, token, tag => SpacesPreconditions.Check(request, tag)),
            ct);
    }

    /// <summary>Replaces the parts of a divisible room. Needs the room's entity tag in <c>If-Match</c>.</summary>
    public Task<SpacesResult<RoomInfo>> SetCompositionAsync(Guid id, RoomCompositionUpdate? body, HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return WriteAsync(
            (scope, token) => body is null
                ? Task.FromResult(SpacesValidation.InvalidResult<RoomInfo>(new() { ["body"] = ["The list of parts is required."] }, "The composition is not valid."))
                : roomService.SetCompositionAsync(scope, id, body.PartRoomIds, token, tag => SpacesPreconditions.Check(request, tag)),
            ct);
    }

    private async Task<SpacesResult<RoomInfo>> WriteAsync(Func<IUnitOfWorkScope, CancellationToken, Task<SpacesResult<RoomInfo>>> write, CancellationToken ct)
    {
        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        var result = await write(scope, ct);
        if (result.IsSuccess)
        {
            await scope.CommitAsync(ct);
        }

        return result;
    }
}
