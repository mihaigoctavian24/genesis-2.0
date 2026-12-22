using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Academic.Application;
using Genesis.Contracts.Academic;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Academic.Endpoints;

/// <summary>Routes of the study programs. There is no delete: a program is deactivated.</summary>
internal static class ProgramEndpoints
{
    public static RouteGroupBuilder MapProgramEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet(
                "/programs",
                async (
                    [FromQuery] Guid? faculty,
                    [FromQuery] string? cycle,
                    [FromQuery] string? language,
                    HttpRequest request,
                    HttpResponse response,
                    [FromServices] Programs programs,
                    CancellationToken ct) =>
                    (await programs.ListAsync(faculty, cycle, language, request.QueryString.Value ?? string.Empty, ct))
                        .ToHttpResult(view => ConditionalGet.Respond(request, response, view.ETag, view.Items)))
            .WithName("listPrograms")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Lists the programs by faculty and code, optionally those of one faculty, cycle or language; answers 304 to a matching If-None-Match.")
            .Produces<ProgramDto[]>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .ProducesProblems(StatusCodes.Status401Unauthorized);

        v1.MapPost(
                "/programs",
                async ([FromBody] ProgramCreate body, HttpResponse response, [FromServices] Programs programs, CancellationToken ct) =>
                    (await programs.CreateAsync(body, ct)).ToHttpResult(info =>
                    {
                        ConcurrencyHeaders.SetETag(response, info.ETag);
                        return TypedResults.Created($"/api/v1/programs/{info.Program.Id}", info.Program);
                    }))
            .WithName("createProgram")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Creates a program with its time grid and calendar mode in a faculty the caller manages; a code already used in the faculty is 409.")
            .RequireAuthorization(Policies.AcademicStructureWrite)
            .WithMetadata(new RequestSizeLimitAttribute(AcademicEndpoints.MaxBodyBytes))
            .Produces<ProgramDto>(StatusCodes.Status201Created)
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status409Conflict,
                StatusCodes.Status422UnprocessableEntity);

        v1.MapPatch(
                "/programs/{id:guid}",
                async (Guid id, [FromBody] ProgramPatch patch, HttpRequest request, HttpResponse response, [FromServices] Programs programs, CancellationToken ct) =>
                    (await programs.PatchAsync(id, patch, request, ct)).ToHttpResult(
                        info =>
                        {
                            ConcurrencyHeaders.SetETag(response, info.ETag);
                            return TypedResults.Ok(info.Program);
                        },
                        response))
            .WithName("patchProgram")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Changes the name, language, study form, calendar mode, time grid, length or active flag of a program of a faculty the caller manages; needs If-Match.")
            .RequireAuthorization(Policies.AcademicStructureWrite)
            .WithMetadata(new RequestSizeLimitAttribute(AcademicEndpoints.MaxBodyBytes))
            .Produces<ProgramDto>(StatusCodes.Status200OK)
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
