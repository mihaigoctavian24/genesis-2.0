using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Exchange.Application;
using Genesis.Contracts.Errors;
using Genesis.Contracts.Exchange;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Exchange.Endpoints;

/// <summary>Route of the onboarding checklist, hosted in Exchange because it reads Academic, Availability and Rules through their ports.</summary>
public static class ChecklistEndpoints
{
    /// <summary>Maps the checklist route onto the version group.</summary>
    public static RouteGroupBuilder MapChecklistEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet(
                "/faculties/{id:guid}/checklist",
                async (Guid id, [FromQuery] string? semester, HttpRequest request, HttpResponse response, [FromServices] FacultyChecklist checklist, CancellationToken ct) =>
                    await checklist.GetAsync(id, semester, request, response, ct))
            .WithName("getFacultyChecklist")
            .WithTags(ImportEndpoints.Tag)
            .WithSummary("The onboarding checklist of a faculty for a semester (an identifier, or current for the semester in progress or the next one): programmes, groups, plans, teachers, availabilities and rules, each done, incomplete or missing; answers 304 to a matching If-None-Match.")
            .RequireAuthorization(Policies.ChecklistRead)
            .Produces<OnboardingChecklistDto>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status422UnprocessableEntity, "application/problem+json");

        return v1;
    }
}
