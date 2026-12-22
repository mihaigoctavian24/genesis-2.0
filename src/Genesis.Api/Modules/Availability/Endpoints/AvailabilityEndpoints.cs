using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Availability.Application;
using Genesis.Contracts.Availability;
using Genesis.Contracts.Errors;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Availability.Endpoints;

/// <summary>Routes of the Availability module under <c>/api/v1</c>.</summary>
public static class AvailabilityEndpoints
{
    internal const string Tag = "Availability";

    /// <summary>Largest body an Availability write accepts: 64 KB.</summary>
    internal const long MaxBodyBytes = 64 * 1024;

    /// <summary>Maps the Availability routes onto the version group.</summary>
    public static RouteGroupBuilder MapAvailabilityEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapTeacherEndpoints();

        v1.MapGet(
                "/teachers/{id:guid}/availability",
                async (Guid id, [FromQuery] Guid? semester, HttpRequest request, HttpResponse response, [FromServices] Availabilities availabilities, CancellationToken ct) =>
                    (await availabilities.GetAsync(id, semester, ct)).ToHttpResult(info => ConditionalGet.Respond(request, response, info.ETag, info.Availability)))
            .WithName("getTeacherAvailability")
            .WithTags(Tag)
            .WithSummary("Returns the recurrent availability of a teacher in a semester, one for all faculties; answers 304 to a matching If-None-Match.")
            .RequireAuthorization(Policies.TeacherSelfService)
            .Produces<AvailabilityDto>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound);

        v1.MapPut(
                "/teachers/{id:guid}/availability",
                async (
                    Guid id,
                    [FromQuery] Guid? semester,
                    [FromBody] AvailabilityUpdate body,
                    HttpRequest request,
                    HttpResponse response,
                    [FromServices] Availabilities availabilities,
                    CancellationToken ct) =>
                    (await availabilities.PutAsync(id, semester, body, request, ct)).ToHttpResult(
                        info =>
                        {
                            ConcurrencyHeaders.SetETag(response, info.ETag);
                            return TypedResults.Ok(info.Availability);
                        },
                        response))
            .WithName("putTeacherAvailability")
            .WithTags(Tag)
            .WithSummary("Replaces the availability of a teacher in a semester; needs If-Match. Only the teacher and the secretariat of an affiliated faculty may; an edit by a secretariat is audited on behalf of the teacher and flagged in the answer.")
            .RequireAuthorization(Policies.TeacherSelfService)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes))
            .Produces<AvailabilityDto>(StatusCodes.Status200OK)
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound,
                StatusCodes.Status409Conflict,
                StatusCodes.Status412PreconditionFailed,
                StatusCodes.Status422UnprocessableEntity,
                StatusCodes.Status428PreconditionRequired);

        return v1;
    }

    /// <summary>Documents the problem responses an Availability route can answer with.</summary>
    internal static RouteHandlerBuilder ProducesProblems(this RouteHandlerBuilder builder, params int[] statuses)
    {
        ArgumentNullException.ThrowIfNull(builder);
        foreach (var status in statuses)
        {
            builder.Produces<GenesisProblem>(status, "application/problem+json");
        }

        return builder;
    }
}
