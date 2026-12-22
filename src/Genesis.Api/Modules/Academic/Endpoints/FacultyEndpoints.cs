using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Academic.Application;
using Genesis.Contracts.Academic;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Academic.Endpoints;

/// <summary>Routes of the faculties. There is no delete: a faculty is deactivated.</summary>
internal static class FacultyEndpoints
{
    public static RouteGroupBuilder MapFacultyEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet(
                "/faculties",
                async (HttpRequest request, HttpResponse response, [FromServices] Faculties faculties, CancellationToken ct) =>
                    (await faculties.ListAsync(ct)).ToHttpResult(view => ConditionalGet.Respond(request, response, view.ETag, view.Items)))
            .WithName("listFaculties")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Lists the faculties by short code, inactive ones included; answers 304 to a matching If-None-Match.")
            .Produces<FacultyDto[]>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .ProducesProblems(StatusCodes.Status401Unauthorized);

        v1.MapPost(
                "/faculties",
                async ([FromBody] FacultyCreate body, HttpResponse response, [FromServices] Faculties faculties, CancellationToken ct) =>
                    (await faculties.CreateAsync(body, ct)).ToHttpResult(info =>
                    {
                        ConcurrencyHeaders.SetETag(response, info.ETag);
                        return TypedResults.Created($"/api/v1/faculties/{info.Faculty.Id}", info.Faculty);
                    }))
            .WithName("createFaculty")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Creates a faculty; a short code already used is 409.")
            .RequireAuthorization(Policies.AcademicAdmin)
            .WithMetadata(new RequestSizeLimitAttribute(AcademicEndpoints.MaxBodyBytes))
            .Produces<FacultyDto>(StatusCodes.Status201Created)
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status409Conflict,
                StatusCodes.Status422UnprocessableEntity);

        v1.MapPatch(
                "/faculties/{id:guid}",
                async (Guid id, [FromBody] FacultyPatch patch, HttpRequest request, HttpResponse response, [FromServices] Faculties faculties, CancellationToken ct) =>
                    (await faculties.PatchAsync(id, patch, request, ct)).ToHttpResult(
                        info =>
                        {
                            ConcurrencyHeaders.SetETag(response, info.ETag);
                            return TypedResults.Ok(info.Faculty);
                        },
                        response))
            .WithName("patchFaculty")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Changes the name, colour, main building or active flag of a faculty; needs If-Match. Deactivating is the way to retire a faculty.")
            .RequireAuthorization(Policies.AcademicReference)
            .WithMetadata(new RequestSizeLimitAttribute(AcademicEndpoints.MaxBodyBytes))
            .Produces<FacultyDto>(StatusCodes.Status200OK)
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound,
                StatusCodes.Status412PreconditionFailed,
                StatusCodes.Status422UnprocessableEntity,
                StatusCodes.Status428PreconditionRequired);

        return v1;
    }
}
