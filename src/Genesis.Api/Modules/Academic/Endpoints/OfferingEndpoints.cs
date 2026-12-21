using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Idempotency;
using Genesis.Api.Modules.Academic.Application;
using Genesis.Contracts;
using Genesis.Contracts.Academic;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Academic.Endpoints;

/// <summary>Routes of the offerings of a semester, their generation from the curricula, and their components.</summary>
internal static class OfferingEndpoints
{
    public static RouteGroupBuilder MapOfferingEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet(
                "/offerings",
                async (
                    [FromQuery] Guid? semester,
                    [FromQuery] Guid? faculty,
                    [FromQuery] Guid? program,
                    [FromQuery] string? status,
                    [FromQuery] bool? joint,
                    [FromQuery] string? cursor,
                    [FromQuery] int? limit,
                    HttpRequest request,
                    HttpResponse response,
                    [FromServices] Offerings offerings,
                    CancellationToken ct) =>
                    (await offerings.ListAsync(new OfferingQuery(semester, faculty, program, status, joint, cursor, limit), request.QueryString.Value ?? string.Empty, ct))
                        .ToHttpResult(view => ConditionalGet.Respond(request, response, view.ETag, view.Page)))
            .WithName("listOfferings")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Lists the offerings the caller may read by course code, in pages, filtered by semester, faculty, program, status and joint; answers 304 to a matching If-None-Match.")
            .RequireAuthorization(Policies.OfferingsRead)
            .Produces<Page<OfferingDto>>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden);

        v1.MapGet(
                "/offerings/{id:guid}",
                async (Guid id, HttpRequest request, HttpResponse response, [FromServices] Offerings offerings, CancellationToken ct) =>
                    (await offerings.GetAsync(id, ct)).ToHttpResult(info => ConditionalGet.Respond(request, response, info.ETag, info.Offering)))
            .WithName("getOffering")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Reads one offering with its entity tag; an offering the caller may not read is 404.")
            .RequireAuthorization(Policies.OfferingsRead)
            .Produces<OfferingDto>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .ProducesProblems(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound);

        v1.MapPost(
                "/offerings",
                async ([FromBody] OfferingCreate body, HttpResponse response, [FromServices] Offerings offerings, CancellationToken ct) =>
                    (await offerings.CreateAsync(body, ct)).ToHttpResult(info =>
                    {
                        ConcurrencyHeaders.SetETag(response, info.ETag);
                        return TypedResults.Created($"/api/v1/offerings/{info.Offering.Id}", info.Offering);
                    }))
            .WithName("createOffering")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Offers one course of a program the caller manages in a semester, with the components, sections and series of the generation; a course already offered is 409.")
            .RequireAuthorization(Policies.AcademicStructureWrite)
            .WithMetadata(new RequestSizeLimitAttribute(AcademicEndpoints.MaxBodyBytes))
            .Produces<OfferingDto>(StatusCodes.Status201Created)
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound,
                StatusCodes.Status409Conflict,
                StatusCodes.Status422UnprocessableEntity);

        v1.MapPatch(
                "/offerings/{id:guid}",
                async (Guid id, [FromBody] OfferingPatch patch, HttpRequest request, HttpResponse response, [FromServices] Offerings offerings, CancellationToken ct) =>
                    (await offerings.PatchAsync(id, patch, request, ct)).ToHttpResult(
                        info =>
                        {
                            ConcurrencyHeaders.SetETag(response, info.ETag);
                            return TypedResults.Ok(info.Offering);
                        },
                        response))
            .WithName("patchOffering")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Changes the status or the delivery period of an offering of a faculty the caller manages; a new period derives the series again. Needs the offering's If-Match tag.")
            .RequireAuthorization(Policies.AcademicStructureWrite)
            .WithMetadata(new RequestSizeLimitAttribute(AcademicEndpoints.MaxBodyBytes))
            .Produces<OfferingDto>(StatusCodes.Status200OK)
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound,
                StatusCodes.Status409Conflict,
                StatusCodes.Status412PreconditionFailed,
                StatusCodes.Status422UnprocessableEntity,
                StatusCodes.Status428PreconditionRequired);

        v1.MapPost(
                "/offerings/generate",
                async ([FromBody] OfferingGenerationRequest body, HttpContext http, [FromServices] Offerings offerings, CancellationToken ct) =>
                    (await offerings.GenerateAsync(body, IdempotencyContext.From(http), ct)).ToHttpResult(result => TypedResults.Ok(result)))
            .WithName("generateOfferings")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Creates or completes the offerings of a semester from the curricula of the given programs and years of study; idempotent on the course and the semester, and on the Idempotency-Key.")
            .RequireAuthorization(Policies.AcademicStructureWrite)
            .WithMetadata(new RequestSizeLimitAttribute(AcademicEndpoints.MaxBodyBytes))
            .WithIdempotency()
            .Produces<OfferingGenerationResultDto>(StatusCodes.Status200OK)
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound,
                StatusCodes.Status409Conflict,
                StatusCodes.Status422UnprocessableEntity);

        v1.MapGet(
                "/offerings/{id:guid}/components",
                async (Guid id, HttpRequest request, HttpResponse response, [FromServices] Offerings offerings, CancellationToken ct) =>
                    (await offerings.ComponentsAsync(id, ct)).ToHttpResult(view => ConditionalGet.Respond(request, response, view.ETag, view.Components)))
            .WithName("listOfferingComponents")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Lists the components of an offering with their sections and meeting series; answers 304 to a matching If-None-Match.")
            .RequireAuthorization(Policies.OfferingsRead)
            .Produces<ComponentDto[]>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .ProducesProblems(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound);

        v1.MapPut(
                "/offerings/{id:guid}/components/{componentId:guid}",
                async (
                    Guid id,
                    Guid componentId,
                    [FromBody] ComponentUpdate update,
                    HttpRequest request,
                    HttpResponse response,
                    [FromServices] Components components,
                    CancellationToken ct) =>
                    (await components.UpdateAsync(id, componentId, update, request, ct)).ToHttpResult(
                        info =>
                        {
                            ConcurrencyHeaders.SetETag(response, info.ETag);
                            return TypedResults.Ok(info.Result);
                        },
                        response))
            .WithName("updateOfferingComponent")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Changes a component of an offering of a faculty the caller manages (sessions, length, audience level, room types, required features, recurrence policy, custom mask, parity) and derives its series again by ordinal, keeping the placements; answers with the component, the series diff and the warnings. Needs the component's or the collection's If-Match tag.")
            .RequireAuthorization(Policies.AcademicStructureWrite)
            .WithMetadata(new RequestSizeLimitAttribute(AcademicEndpoints.MaxBodyBytes))
            .Produces<ComponentUpdateResultDto>(StatusCodes.Status200OK)
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound,
                StatusCodes.Status409Conflict,
                StatusCodes.Status412PreconditionFailed,
                StatusCodes.Status422UnprocessableEntity,
                StatusCodes.Status428PreconditionRequired);

        v1.MapGet(
                "/offerings/{id:guid}/sections",
                async (Guid id, HttpRequest request, HttpResponse response, [FromServices] Sections sections, CancellationToken ct) =>
                    (await sections.GetAsync(id, ct)).ToHttpResult(view => ConditionalGet.Respond(request, response, view.ETag, view.Sections)))
            .WithName("listOfferingSections")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Lists the sections of an offering with their student groups, teachers, scheduling faculty, meeting series and capacity warnings; answers 304 to a matching If-None-Match.")
            .RequireAuthorization(Policies.OfferingsRead)
            .Produces<SectionDto[]>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .ProducesProblems(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound);

        v1.MapPut(
                "/offerings/{id:guid}/sections",
                async (
                    Guid id,
                    [FromBody] SectionInput[] body,
                    HttpRequest request,
                    HttpResponse response,
                    [FromServices] Sections sections,
                    CancellationToken ct) =>
                    (await sections.ReplaceAsync(id, body, request, ct)).ToHttpResult(
                        view =>
                        {
                            ConcurrencyHeaders.SetETag(response, view.ETag);
                            return TypedResults.Ok(view.Sections);
                        },
                        response))
            .WithName("replaceOfferingSections")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Replaces the sections of an offering of a faculty the caller manages: groups, teachers (each affiliated with the scheduling faculty) and the scheduling faculty; a section is matched by label, a missing one is removed unless placements refer to it. Needs the sections' If-Match tag.")
            .RequireAuthorization(Policies.AcademicStructureWrite)
            .WithMetadata(new RequestSizeLimitAttribute(AcademicEndpoints.MaxBodyBytes))
            .Produces<SectionDto[]>(StatusCodes.Status200OK)
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound,
                StatusCodes.Status409Conflict,
                StatusCodes.Status412PreconditionFailed,
                StatusCodes.Status422UnprocessableEntity,
                StatusCodes.Status428PreconditionRequired);

        v1.MapGet(
                "/offerings/{id:guid}/audience",
                async (Guid id, HttpRequest request, HttpResponse response, [FromServices] Audience audience, CancellationToken ct) =>
                    (await audience.GetAsync(id, ct)).ToHttpResult(view => ConditionalGet.Respond(request, response, view.ETag, view.Audience)))
            .WithName("getOfferingAudience")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Lists the student groups an offering is taught to, with the state of the agreement of other faculties and the capacity warnings of their sections; answers 304 to a matching If-None-Match.")
            .RequireAuthorization(Policies.OfferingsRead)
            .Produces<AudienceDto[]>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .ProducesProblems(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound);

        v1.MapPut(
                "/offerings/{id:guid}/audience",
                async (
                    Guid id,
                    [FromBody] AudienceInput[] body,
                    HttpRequest request,
                    HttpResponse response,
                    [FromServices] Audience audience,
                    CancellationToken ct) =>
                    (await audience.ReplaceAsync(id, body, request, ct)).ToHttpResult(
                        view =>
                        {
                            ConcurrencyHeaders.SetETag(response, view.ETag);
                            return TypedResults.Ok(view.Audience);
                        },
                        response))
            .WithName("replaceOfferingAudience")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Replaces the audience of an offering of a faculty the caller manages: a group of the same faculty is accepted at once, a group of another faculty is proposed to that faculty, and a rejected group named again is proposed again. Needs the audience's If-Match tag.")
            .RequireAuthorization(Policies.AcademicStructureWrite)
            .WithMetadata(new RequestSizeLimitAttribute(AcademicEndpoints.MaxBodyBytes))
            .Produces<AudienceDto[]>(StatusCodes.Status200OK)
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
}
