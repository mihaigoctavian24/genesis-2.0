using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Spaces.Application;
using Genesis.Contracts.Errors;
using Genesis.Contracts.Spaces;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Spaces.Endpoints;

/// <summary>Routes of the room-feature catalog. A new equipment key needs no schema change.</summary>
internal static class RoomFeatureEndpoints
{
    public static RouteGroupBuilder MapRoomFeatureEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet(
                "/room-features",
                async (HttpRequest request, HttpResponse response, [FromServices] RoomFeatures features, CancellationToken ct) =>
                    (await features.ListAsync(ct)).ToHttpResult(view => ConditionalGet.Respond(request, response, view.ETag, view.Features)))
            .WithName("listRoomFeatures")
            .WithTags(SpacesEndpoints.Tag)
            .WithSummary("Lists the room-feature catalog; answers 304 to a matching If-None-Match. Open to every signed-in account on purpose: the catalog names the features a room shows.")
            .RequireAuthorization()
            .Produces<RoomFeatureDto[]>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json");

        v1.MapPut(
                "/room-features/{key}",
                async (string key, [FromBody] RoomFeatureUpsert body, HttpRequest request, HttpResponse response, [FromServices] RoomFeatures features, CancellationToken ct) =>
                    (await features.PutAsync(key, body, request, ct)).ToHttpResult(
                        put =>
                        {
                            ConcurrencyHeaders.SetETag(response, put.View.ETag);
                            return put.Created
                                ? TypedResults.Created("/api/v1/room-features", put.View.Feature)
                                : TypedResults.Ok(put.View.Feature);
                        },
                        response))
            .WithName("putRoomFeature")
            .WithTags(SpacesEndpoints.Tag)
            .WithSummary("Creates a room feature or replaces its definition; replacing needs If-Match, and a type or option rooms still use is 409.")
            .RequireAuthorization(Policies.SpacesWrite)
            .WithMetadata(new RequestSizeLimitAttribute(SpacesEndpoints.MaxBodyBytes))
            .Produces<RoomFeatureDto>(StatusCodes.Status200OK)
            .Produces<RoomFeatureDto>(StatusCodes.Status201Created)
            .Produces<GenesisProblem>(StatusCodes.Status400BadRequest, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status409Conflict, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status412PreconditionFailed, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status428PreconditionRequired, "application/problem+json");

        return v1;
    }
}
