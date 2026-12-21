using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Calendar.Application;
using Genesis.Contracts.Calendar;
using Genesis.Contracts.Errors;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Calendar.Endpoints;

/// <summary>Routes of the institution's time grids. There is no delete: programs reference their grid.</summary>
internal static class TimeGridEndpoints
{
    /// <summary>Largest body a time grid write accepts: 32 KB.</summary>
    internal const long MaxBodyBytes = 32 * 1024;

    public static RouteGroupBuilder MapTimeGridEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet(
                "/time-grids",
                async (HttpRequest request, HttpResponse response, [FromServices] TimeGrids grids, CancellationToken ct) =>
                    (await grids.ListAsync(ct)).ToHttpResult(view => ConditionalGet.Respond(request, response, view.ETag, view.Grids)))
            .WithName("listTimeGrids")
            .WithTags(CalendarEndpoints.Tag)
            .WithSummary("Lists the time grids: tick, daily windows and allowed start times; answers 304 to a matching If-None-Match.")
            .Produces<TimeGridDto[]>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json");

        v1.MapGet(
                "/time-grids/{id:guid}",
                async (Guid id, HttpRequest request, HttpResponse response, [FromServices] TimeGrids grids, CancellationToken ct) =>
                    (await grids.GetAsync(id, ct)).ToHttpResult(view => ConditionalGet.Respond(request, response, view.ETag, view.Grid)))
            .WithName("getTimeGrid")
            .WithTags(CalendarEndpoints.Tag)
            .WithSummary("Returns one time grid with the entity tag its update needs; answers 304 to a matching If-None-Match.")
            .Produces<TimeGridDto>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json");

        v1.MapPost(
                "/time-grids",
                async ([FromBody] TimeGridCreate body, HttpResponse response, [FromServices] TimeGrids grids, CancellationToken ct) =>
                    (await grids.CreateAsync(body, ct)).ToHttpResult(view =>
                    {
                        ConcurrencyHeaders.SetETag(response, view.ETag);
                        return TypedResults.Created($"/api/v1/time-grids/{view.Grid.Id}", view.Grid);
                    }))
            .WithName("createTimeGrid")
            .WithTags(CalendarEndpoints.Tag)
            .WithSummary("Creates a time grid; the definition is validated by the scheduling domain.")
            .RequireAuthorization(Policies.CalendarWrite)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes))
            .Produces<TimeGridDto>(StatusCodes.Status201Created)
            .Produces<GenesisProblem>(StatusCodes.Status400BadRequest, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status409Conflict, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status422UnprocessableEntity, "application/problem+json");

        v1.MapPatch(
                "/time-grids/{id:guid}",
                async (Guid id, [FromBody] TimeGridPatch patch, HttpRequest request, HttpResponse response, [FromServices] TimeGrids grids, CancellationToken ct) =>
                    (await grids.PatchAsync(id, patch, request, ct)).ToHttpResult(
                        view =>
                        {
                            ConcurrencyHeaders.SetETag(response, view.ETag);
                            return TypedResults.Ok(view.Grid);
                        },
                        response))
            .WithName("updateTimeGrid")
            .WithTags(CalendarEndpoints.Tag)
            .WithSummary("Changes the name, tick, windows or start times of a time grid; needs If-Match.")
            .RequireAuthorization(Policies.CalendarWrite)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes))
            .Produces<TimeGridDto>(StatusCodes.Status200OK)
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
