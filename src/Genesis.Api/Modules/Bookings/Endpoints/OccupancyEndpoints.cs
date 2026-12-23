using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Bookings.Application;
using Genesis.Contracts.Bookings;
using Genesis.Contracts.Errors;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Bookings.Endpoints;

/// <summary>Routes of the occupancy of rooms, hosted by Bookings because it alone reads the commitment registry.</summary>
internal static class OccupancyEndpoints
{
    public static RouteGroupBuilder MapOccupancyEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet(
                "/rooms/{id:guid}/occupancy",
                async (
                    Guid id,
                    [FromQuery] string? semester,
                    [FromQuery] int? week,
                    HttpRequest request,
                    HttpResponse response,
                    [FromServices] RoomOccupancy occupancy,
                    CancellationToken ct) =>
                    (await occupancy.GetAsync(id, semester, week, ct))
                        .ToHttpResult(view => ConditionalGet.Respond(request, response, view.ETag, view.Occupancy)))
            .WithName("getRoomOccupancy")
            .WithTags(BookingsEndpoints.Tag)
            .WithSummary("What occupies a room during a teaching week (semester is an identifier or current): the live commitments of the room, its parts and its whole, with the faculty and kind of each and the bookings of the general secretariat told apart; a faculty secretariat sees no title on the commitments of other faculties; answers 304 to a matching If-None-Match.")
            .RequireAuthorization(Policies.OccupancyRead)
            .Produces<RoomOccupancyDto>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status422UnprocessableEntity, "application/problem+json");

        v1.MapGet(
                "/semesters/{id}/occupancy-heatmap",
                async (
                    string id,
                    [FromQuery] int? week,
                    [FromQuery] string? building,
                    [FromQuery] string? roomType,
                    HttpRequest request,
                    HttpResponse response,
                    [FromServices] OccupancyHeatmap heatmap,
                    CancellationToken ct) =>
                    (await heatmap.GetAsync(id, week, building, roomType, ct))
                        .ToHttpResult(view => ConditionalGet.Respond(request, response, view.ETag, view.Heatmap)))
            .WithName("getOccupancyHeatmap")
            .WithTags(BookingsEndpoints.Tag)
            .WithSummary("How crowded the active physical rooms are in a teaching week (the id is a semester identifier or current; the week defaults to the current one): for each weekday and teaching slot, the share of rooms with a live commitment, filtered by building and room type; answers 304 to a matching If-None-Match.")
            .RequireAuthorization(Policies.OccupancyRead)
            .Produces<OccupancyHeatmapDto>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .Produces<GenesisProblem>(StatusCodes.Status400BadRequest, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status422UnprocessableEntity, "application/problem+json");

        return v1;
    }
}
