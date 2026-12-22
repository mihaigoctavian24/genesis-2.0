using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Spaces.Application;
using Genesis.Contracts.Errors;
using Genesis.Contracts.Spaces;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Spaces.Endpoints;

/// <summary>Routes of the buildings. There is no delete: a building is deactivated.</summary>
internal static class BuildingEndpoints
{
    public static RouteGroupBuilder MapBuildingEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet(
                "/buildings",
                async (HttpRequest request, HttpResponse response, [FromServices] Buildings buildings, CancellationToken ct) =>
                    (await buildings.ListAsync(ct)).ToHttpResult(view => ConditionalGet.Respond(request, response, view.ETag, view.Buildings)))
            .WithName("listBuildings")
            .WithTags(SpacesEndpoints.Tag)
            .WithSummary("Lists the buildings by code, inactive ones included; answers 304 to a matching If-None-Match. Open to every signed-in account on purpose: a timetable shows students where its rooms are.")
            .RequireAuthorization()
            .Produces<BuildingDto[]>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json");

        v1.MapPost(
                "/buildings",
                async ([FromBody] BuildingCreate body, HttpResponse response, [FromServices] Buildings buildings, CancellationToken ct) =>
                    (await buildings.CreateAsync(body, ct)).ToHttpResult(info =>
                    {
                        ConcurrencyHeaders.SetETag(response, info.ETag);
                        return TypedResults.Created("/api/v1/buildings", info.Building);
                    }))
            .WithName("createBuilding")
            .WithTags(SpacesEndpoints.Tag)
            .WithSummary("Creates a building; a code already used is 409.")
            .RequireAuthorization(Policies.SpacesWrite)
            .WithMetadata(new RequestSizeLimitAttribute(SpacesEndpoints.MaxBodyBytes))
            .Produces<BuildingDto>(StatusCodes.Status201Created)
            .Produces<GenesisProblem>(StatusCodes.Status400BadRequest, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status409Conflict, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status422UnprocessableEntity, "application/problem+json");

        v1.MapPatch(
                "/buildings/{id:guid}",
                async (Guid id, [FromBody] BuildingPatch patch, HttpRequest request, HttpResponse response, [FromServices] Buildings buildings, CancellationToken ct) =>
                    (await buildings.PatchAsync(id, patch, request, ct)).ToHttpResult(
                        info =>
                        {
                            ConcurrencyHeaders.SetETag(response, info.ETag);
                            return TypedResults.Ok(info.Building);
                        },
                        response))
            .WithName("patchBuilding")
            .WithTags(SpacesEndpoints.Tag)
            .WithSummary("Changes the name, address, location or active flag of a building; needs If-Match. Deactivating is the way to retire a building, once none of its rooms is active (409 otherwise).")
            .RequireAuthorization(Policies.SpacesWrite)
            .WithMetadata(new RequestSizeLimitAttribute(SpacesEndpoints.MaxBodyBytes))
            .Produces<BuildingDto>(StatusCodes.Status200OK)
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
