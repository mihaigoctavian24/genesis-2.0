using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Calendar.Application;
using Genesis.Contracts.Calendar;
using Genesis.Contracts.Errors;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Calendar.Endpoints;

/// <summary>Routes of the planning phases of a semester.</summary>
internal static class PlanningPhaseEndpoints
{
    public static RouteGroupBuilder MapPlanningPhaseEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet(
                "/semesters/{id:guid}/phases",
                async (Guid id, HttpResponse response, [FromServices] PlanningPhases phases, CancellationToken ct) =>
                    (await phases.ListAsync(id, ct)).ToHttpResult(view =>
                    {
                        ConcurrencyHeaders.SetETag(response, view.ETag);
                        return TypedResults.Ok(view.Phases);
                    }))
            .WithName("listPlanningPhases")
            .WithTags(CalendarEndpoints.Tag)
            .WithSummary("Lists the dates of the planning phases 0 to 5 of a semester; empty until the general secretariat sets them.")
            .Produces<PlanningPhaseDto[]>(StatusCodes.Status200OK)
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json");

        v1.MapPut(
                "/semesters/{id:guid}/phases",
                async (Guid id, [FromBody] PlanningPhaseInput[] body, HttpRequest request, HttpResponse response, [FromServices] PlanningPhases phases, CancellationToken ct) =>
                    (await phases.ReplaceAsync(id, body, request, ct)).ToHttpResult(
                        view =>
                        {
                            ConcurrencyHeaders.SetETag(response, view.ETag);
                            return TypedResults.Ok(view.Phases);
                        },
                        response))
            .WithName("replacePlanningPhases")
            .WithTags(CalendarEndpoints.Tag)
            .WithSummary("Sets the six planning phases in chronological order; needs If-Match and stays allowed after publication.")
            .RequireAuthorization(Policies.CalendarWrite)
            .WithMetadata(new RequestSizeLimitAttribute(CalendarEndpoints.MaxBodyBytes))
            .Produces<PlanningPhaseDto[]>(StatusCodes.Status200OK)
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
