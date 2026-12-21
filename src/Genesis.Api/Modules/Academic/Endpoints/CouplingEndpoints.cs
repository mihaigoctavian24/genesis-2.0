using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Idempotency;
using Genesis.Api.Modules.Academic.Application;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Contracts.Academic;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Academic.Endpoints;

/// <summary>Routes of the agreement of a faculty to teach a group of its own in another faculty's offering, and the list of those agreements.</summary>
internal static class CouplingEndpoints
{
    public static RouteGroupBuilder MapCouplingEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapPost(
                "/offerings/{id:guid}/audience/{groupId:guid}/accept",
                async (Guid id, Guid groupId, HttpContext http, [FromServices] Audience audience, CancellationToken ct) =>
                    (await audience.AcceptAsync(id, groupId, IdempotencyContext.From(http), ct)).ToHttpResult(result => TypedResults.Ok(result)))
            .WithName("acceptCoupling")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("The secretariat of the faculty of the group accepts a group the offering's faculty proposed; only a proposed group can be accepted, and a retry with the same Idempotency-Key gets the same response.")
            .RequireAuthorization(Policies.AcademicStructureWrite)
            .WithIdempotency()
            .Produces<AudienceDto>(StatusCodes.Status200OK)
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound,
                StatusCodes.Status409Conflict);

        v1.MapPost(
                "/offerings/{id:guid}/audience/{groupId:guid}/reject",
                async (Guid id, Guid groupId, [FromBody] CouplingDecision body, HttpContext http, [FromServices] Audience audience, CancellationToken ct) =>
                    (await audience.RejectAsync(id, groupId, body, IdempotencyContext.From(http), ct)).ToHttpResult(result => TypedResults.Ok(result)))
            .WithName("rejectCoupling")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("The secretariat of the faculty of the group rejects a proposed group with a reason the offering's faculty reads; a retry with the same Idempotency-Key gets the same response.")
            .RequireAuthorization(Policies.AcademicStructureWrite)
            .WithMetadata(new RequestSizeLimitAttribute(AcademicEndpoints.MaxBodyBytes))
            .WithIdempotency()
            .Produces<AudienceDto>(StatusCodes.Status200OK)
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound,
                StatusCodes.Status409Conflict,
                StatusCodes.Status422UnprocessableEntity);

        v1.MapPost(
                "/offerings/{id:guid}/audience/{groupId:guid}/comment",
                async (Guid id, Guid groupId, [FromBody] CouplingComment body, [FromServices] Audience audience, CancellationToken ct) =>
                    (await audience.CommentAsync(id, groupId, body, ct)).ToHttpResult(result => TypedResults.Ok(result)))
            .WithName("commentCoupling")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("The secretariat of the faculty of the group asks for a change in a proposed group without deciding; the group stays proposed.")
            .RequireAuthorization(Policies.AcademicStructureWrite)
            .WithMetadata(new RequestSizeLimitAttribute(AcademicEndpoints.MaxBodyBytes))
            .Produces<AudienceDto>(StatusCodes.Status200OK)
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound,
                StatusCodes.Status409Conflict,
                StatusCodes.Status422UnprocessableEntity);

        v1.MapGet(
                "/couplings",
                async (
                    [FromQuery] Guid? semester,
                    [FromQuery] string? status,
                    [FromQuery] string? direction,
                    HttpRequest request,
                    HttpResponse response,
                    [FromServices] Couplings couplings,
                    CancellationToken ct) =>
                    (await couplings.ListAsync(new CouplingQuery(semester, status, direction), ct))
                        .ToHttpResult(view => ConditionalGet.Respond(request, response, view.ETag, view.Couplings)))
            .WithName("listCouplings")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Lists the groups of another faculty that the caller's faculties proposed (outgoing) or were proposed (incoming), with the state of each agreement, filtered by semester and status; the general secretariat sees all. Answers 304 to a matching If-None-Match.")
            .RequireAuthorization(Policies.CouplingsRead)
            .Produces<CouplingDto[]>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden);

        return v1;
    }
}
