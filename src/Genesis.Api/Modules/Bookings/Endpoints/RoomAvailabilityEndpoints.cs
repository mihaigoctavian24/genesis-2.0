using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Modules.Bookings.Application;
using Genesis.Api.Modules.Spaces.Public;
using Genesis.Contracts.Errors;
using Genesis.Contracts.Spaces;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Bookings.Endpoints;

/// <summary>Routes of the Bookings module under <c>/api/v1</c>.</summary>
public static class BookingsEndpoints
{
    internal const string Tag = "Bookings";

    /// <summary>Maps the Bookings routes onto the version group.</summary>
    public static RouteGroupBuilder MapBookingsEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapRoomAvailabilityEndpoints();
        v1.MapOccupancyEndpoints();
        v1.MapBookingEndpoints();
        return v1;
    }
}

/// <summary>The rooms free in an interval, hosted by Bookings because it alone reads the commitment registry.</summary>
internal static class RoomAvailabilityEndpoints
{
    public static RouteGroupBuilder MapRoomAvailabilityEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet(
                "/rooms/availability",
                async (
                    [FromQuery] string? from,
                    [FromQuery] string? to,
                    [FromQuery] Guid? semester,
                    [FromQuery] int? week,
                    [FromQuery] int? day,
                    [FromQuery] string? start,
                    [FromQuery] string? end,
                    [FromQuery] string[]? building,
                    [FromQuery] int? floor,
                    [FromQuery] int? minCapacity,
                    [FromQuery] string[]? type,
                    [FromQuery] string[]? feature,
                    [FromQuery] string? q,
                    [FromQuery] string? purpose,
                    [FromQuery] bool? includeVirtual,
                    [FromQuery] string? sort,
                    [FromServices] RoomAvailability availability,
                    CancellationToken ct) =>
                    (await availability.ListAsync(
                            new RoomAvailabilityQuery(
                                new RoomSearchQuery(building, floor, minCapacity, type, feature, q, true, purpose, includeVirtual, sort),
                                from,
                                to,
                                semester,
                                week,
                                day,
                                start,
                                end),
                            ct))
                        .ToHttpResult(rooms => TypedResults.Ok(rooms)))
            .WithName("listAvailableRooms")
            .WithTags(BookingsEndpoints.Tag)
            .WithSummary("Lists the active rooms that are free in an interval (from and to, or semester, week, day, start and end), with the filters of GET /rooms; the smallest sufficient room comes first with a minimum capacity.")
            .RequireAuthorization(Policies.RoomAvailabilityRead)
            .Produces<RoomAvailabilityDto[]>(StatusCodes.Status200OK)
            .Produces<GenesisProblem>(StatusCodes.Status400BadRequest, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json");

        return v1;
    }
}
