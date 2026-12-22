using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Spaces.Application;
using Genesis.Api.Modules.Spaces.Public;
using Genesis.Contracts;
using Genesis.Contracts.Errors;
using Genesis.Contracts.Spaces;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Spaces.Endpoints;

/// <summary>Routes of the rooms. There is no delete: a room is deactivated.</summary>
internal static class RoomEndpoints
{
    public static RouteGroupBuilder MapRoomEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapPost(
                "/rooms",
                async ([FromBody] RoomCreate body, HttpResponse response, [FromServices] Rooms rooms, CancellationToken ct) =>
                    (await rooms.CreateAsync(body, ct)).ToHttpResult(info =>
                    {
                        ConcurrencyHeaders.SetETag(response, info.ETag);
                        return TypedResults.Created($"/api/v1/rooms/{info.Room.Id}", info.Room);
                    }))
            .WithName("createRoom")
            .WithTags(SpacesEndpoints.Tag)
            .WithSummary("Creates a room; features are validated against the catalog, a number already used in the building is 409.")
            .RequireAuthorization(Policies.SpacesWrite)
            .WithMetadata(new RequestSizeLimitAttribute(SpacesEndpoints.MaxBodyBytes))
            .Produces<RoomDto>(StatusCodes.Status201Created)
            .Produces<GenesisProblem>(StatusCodes.Status400BadRequest, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status409Conflict, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status422UnprocessableEntity, "application/problem+json");

        v1.MapGet(
                "/rooms",
                async (
                    [FromQuery] string[]? building,
                    [FromQuery] int? floor,
                    [FromQuery] int? minCapacity,
                    [FromQuery] string[]? type,
                    [FromQuery] string[]? feature,
                    [FromQuery] string? q,
                    [FromQuery] bool? active,
                    [FromQuery] string? purpose,
                    [FromQuery] bool? includeVirtual,
                    [FromQuery] string? sort,
                    [FromQuery] string? cursor,
                    [FromQuery] int? limit,
                    HttpRequest request,
                    HttpResponse response,
                    [FromServices] Rooms rooms,
                    CancellationToken ct) =>
                    (await rooms.SearchAsync(
                            new RoomSearchQuery(building, floor, minCapacity, type, feature, q, active, purpose, includeVirtual, sort, cursor, limit),
                            request.QueryString.Value ?? string.Empty,
                            ct))
                        .ToHttpResult(view => ConditionalGet.Respond(request, response, view.ETag, view.Page)))
            .WithName("listRooms")
            .WithTags(SpacesEndpoints.Tag)
            .WithSummary("Searches rooms by building, floor, minimum capacity, type, features, text, activity and purpose; the smallest sufficient room comes first with a minimum capacity. Answers 304 to a matching If-None-Match.")
            .RequireAuthorization(Policies.RoomsRead)
            .Produces<Page<RoomDto>>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .Produces<GenesisProblem>(StatusCodes.Status400BadRequest, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json");

        v1.MapGet(
                "/rooms/{id:guid}",
                async (Guid id, HttpRequest request, HttpResponse response, [FromServices] Rooms rooms, CancellationToken ct) =>
                    (await rooms.GetAsync(id, ct)).ToHttpResult(info => ConditionalGet.Respond(request, response, info.ETag, info.Room)))
            .WithName("getRoom")
            .WithTags(SpacesEndpoints.Tag)
            .WithSummary("Returns one room with its parts and the entity tag its changes need; answers 304 to a matching If-None-Match.")
            .RequireAuthorization(Policies.RoomsRead)
            .Produces<RoomDto>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json");

        v1.MapPatch(
                "/rooms/{id:guid}",
                async (Guid id, [FromBody] RoomPatch patch, HttpRequest request, HttpResponse response, [FromServices] Rooms rooms, CancellationToken ct) =>
                    (await rooms.PatchAsync(id, patch, request, ct)).ToHttpResult(
                        info =>
                        {
                            ConcurrencyHeaders.SetETag(response, info.ETag);
                            return TypedResults.Ok(info.Room);
                        },
                        response))
            .WithName("patchRoom")
            .WithTags(SpacesEndpoints.Tag)
            .WithSummary("Changes a room; needs If-Match. Deactivating it, lowering its capacity, changing its type or keeping it for events only while a published timetable or a future event booking uses it is 409.")
            .RequireAuthorization(Policies.SpacesWrite)
            .WithMetadata(new RequestSizeLimitAttribute(SpacesEndpoints.MaxBodyBytes))
            .Produces<RoomDto>(StatusCodes.Status200OK)
            .Produces<GenesisProblem>(StatusCodes.Status400BadRequest, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status409Conflict, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status412PreconditionFailed, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status428PreconditionRequired, "application/problem+json");

        v1.MapPut(
                "/rooms/{id:guid}/composition",
                async (Guid id, [FromBody] RoomCompositionUpdate body, HttpRequest request, HttpResponse response, [FromServices] Rooms rooms, CancellationToken ct) =>
                    (await rooms.SetCompositionAsync(id, body, request, ct)).ToHttpResult(
                        info =>
                        {
                            ConcurrencyHeaders.SetETag(response, info.ETag);
                            return TypedResults.Ok(info.Room);
                        },
                        response))
            .WithName("putRoomComposition")
            .WithTags(SpacesEndpoints.Tag)
            .WithSummary("Replaces the parts of a divisible room; needs If-Match. The parts are in the same building, active, not virtual, no larger than the whole and not parts of another room.")
            .RequireAuthorization(Policies.SpacesWrite)
            .WithMetadata(new RequestSizeLimitAttribute(SpacesEndpoints.MaxBodyBytes))
            .Produces<RoomDto>(StatusCodes.Status200OK)
            .Produces<GenesisProblem>(StatusCodes.Status400BadRequest, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status409Conflict, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status412PreconditionFailed, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status428PreconditionRequired, "application/problem+json");

        return v1;
    }
}
