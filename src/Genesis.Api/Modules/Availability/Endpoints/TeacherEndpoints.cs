using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Availability.Application;
using Genesis.Contracts;
using Genesis.Contracts.Availability;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Availability.Endpoints;

/// <summary>Routes of the teachers. There is no delete: a teacher is deactivated.</summary>
internal static class TeacherEndpoints
{
    public static RouteGroupBuilder MapTeacherEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet(
                "/teachers",
                async (
                    [FromQuery] string? q,
                    [FromQuery] Guid? faculty,
                    [FromQuery] string? cursor,
                    [FromQuery] int? limit,
                    HttpRequest request,
                    HttpResponse response,
                    [FromServices] Teachers teachers,
                    CancellationToken ct) =>
                    (await teachers.ListAsync(new Teachers.TeacherQuery(q, faculty, cursor, limit), request.QueryString.Value ?? string.Empty, ct))
                        .ToHttpResult(view => ConditionalGet.Respond(request, response, view.ETag, view.Page)))
            .WithName("listTeachers")
            .WithTags(AvailabilityEndpoints.Tag)
            .WithSummary("Searches the teachers by name and affiliated faculty, by name; the e-mail address is shown only for the teachers the caller manages. Answers 304 to a matching If-None-Match.")
            .RequireAuthorization(Policies.TeachersManage)
            .Produces<Page<TeacherDto>>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden);

        v1.MapPost(
                "/teachers",
                async ([FromBody] TeacherCreate body, HttpResponse response, [FromServices] Teachers teachers, CancellationToken ct) =>
                    (await teachers.CreateAsync(body, ct)).ToHttpResult(upsert =>
                    {
                        ConcurrencyHeaders.SetETag(response, upsert.Teacher.ETag);
                        return upsert.Created
                            ? TypedResults.Created($"/api/v1/teachers/{upsert.Teacher.Teacher.Id}", upsert.Teacher.Teacher)
                            : (IResult)TypedResults.Ok(upsert.Teacher.Teacher);
                    }))
            .WithName("createTeacher")
            .WithTags(AvailabilityEndpoints.Tag)
            .WithSummary("Adds a teacher or finds the one with this e-mail address (201 new, 200 existing); a faculty secretariat's faculty is added to an existing teacher's affiliations.")
            .RequireAuthorization(Policies.TeachersManage)
            .WithMetadata(new RequestSizeLimitAttribute(AvailabilityEndpoints.MaxBodyBytes))
            .Produces<TeacherDto>(StatusCodes.Status201Created)
            .Produces<TeacherDto>(StatusCodes.Status200OK)
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status409Conflict,
                StatusCodes.Status422UnprocessableEntity);

        v1.MapGet(
                "/teachers/{id:guid}",
                async (Guid id, HttpRequest request, HttpResponse response, [FromServices] Teachers teachers, CancellationToken ct) =>
                    (await teachers.GetAsync(id, ct)).ToHttpResult(view => ConditionalGet.Respond(request, response, view.ETag, view.Teacher)))
            .WithName("getTeacher")
            .WithTags(AvailabilityEndpoints.Tag)
            .WithSummary("Returns one teacher with the faculties they are affiliated with; the e-mail address only for the general secretariat, an affiliated secretariat and the teacher. Answers 304 to a matching If-None-Match.")
            .RequireAuthorization(Policies.TeacherSelfService)
            .Produces<TeacherDto>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .ProducesProblems(
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound);

        v1.MapPatch(
                "/teachers/{id:guid}",
                async (Guid id, [FromBody] TeacherPatch patch, HttpRequest request, HttpResponse response, [FromServices] Teachers teachers, CancellationToken ct) =>
                    (await teachers.PatchAsync(id, patch, request, ct)).ToHttpResult(
                        info =>
                        {
                            ConcurrencyHeaders.SetETag(response, info.ETag);
                            return TypedResults.Ok(info.Teacher);
                        },
                        response))
            .WithName("patchTeacher")
            .WithTags(AvailabilityEndpoints.Tag)
            .WithSummary("Changes the administrative data of a teacher; needs If-Match. A teacher changes only their own title and preferences, and only the general secretariat the primary faculty.")
            .RequireAuthorization(Policies.TeacherSelfService)
            .WithMetadata(new RequestSizeLimitAttribute(AvailabilityEndpoints.MaxBodyBytes))
            .Produces<TeacherDto>(StatusCodes.Status200OK)
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound,
                StatusCodes.Status412PreconditionFailed,
                StatusCodes.Status422UnprocessableEntity,
                StatusCodes.Status428PreconditionRequired);

        v1.MapPut(
                "/teachers/{id:guid}/affiliations",
                async (Guid id, [FromBody] TeacherAffiliationDto[] body, HttpRequest request, HttpResponse response, [FromServices] Teachers teachers, CancellationToken ct) =>
                    (await teachers.SetAffiliationsAsync(id, body, request, ct)).ToHttpResult(
                        info =>
                        {
                            ConcurrencyHeaders.SetETag(response, info.ETag);
                            return TypedResults.Ok(info.Teacher);
                        },
                        response))
            .WithName("putTeacherAffiliations")
            .WithTags(AvailabilityEndpoints.Tag)
            .WithSummary("Replaces the faculties a teacher is affiliated with; needs If-Match. The general secretariat sets any, a faculty secretariat only the affiliation of its own faculty.")
            .RequireAuthorization(Policies.TeachersManage)
            .WithMetadata(new RequestSizeLimitAttribute(AvailabilityEndpoints.MaxBodyBytes))
            .Produces<TeacherDto>(StatusCodes.Status200OK)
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
