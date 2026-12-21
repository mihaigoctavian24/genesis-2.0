using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.RateLimiting;
using Genesis.Api.Modules.Identity.Application;
using Genesis.Contracts.Errors;
using Genesis.Contracts.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Identity.Endpoints;

/// <summary>Routes of the institution record.</summary>
internal static class InstitutionEndpoints
{
    private const int MaxBodyBytes = 16 * 1024;

    public static RouteGroupBuilder MapInstitutionEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet("/institution", async (HttpResponse response, [FromServices] InstitutionService institution, CancellationToken ct) =>
                (await institution.GetAsync(ct)).ToHttpResult(view =>
                {
                    ConcurrencyHeaders.SetETag(response, view.ETag);
                    return TypedResults.Ok(view.Institution);
                }))
            .WithName("getInstitution")
            .WithTags(MeEndpoints.Tag)
            .WithSummary("Returns the institution's public record: names, logo and e-mail domains. Needs no sign-in.")
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitSetup.Anon)
            .Produces<InstitutionDto>(StatusCodes.Status200OK)
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json");

        v1.MapPut(
                "/institution",
                async ([FromBody] InstitutionUpdate request, HttpRequest http, HttpResponse response, [FromServices] InstitutionService institution, CancellationToken ct) =>
                    (await institution.UpdateAsync(request, http, ct)).ToHttpResult(
                        view =>
                        {
                            ConcurrencyHeaders.SetETag(response, view.ETag);
                            return TypedResults.Ok(view.Institution);
                        },
                        response))
            .WithName("updateInstitution")
            .WithTags(MeEndpoints.Tag)
            .WithSummary("Replaces the institution's record; needs an administrator in a second-factor session and If-Match.")
            .RequireAuthorization(Policies.InstitutionWrite)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes))
            .Produces<InstitutionDto>(StatusCodes.Status200OK)
            .Produces<GenesisProblem>(StatusCodes.Status400BadRequest, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status412PreconditionFailed, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status428PreconditionRequired, "application/problem+json");

        return v1;
    }
}
