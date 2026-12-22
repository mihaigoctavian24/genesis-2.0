using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Academic.Application;
using Genesis.Contracts;
using Genesis.Contracts.Academic;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Academic.Endpoints;

/// <summary>Routes of the courses of the curricula.</summary>
internal static class CourseEndpoints
{
    public static RouteGroupBuilder MapCourseEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet(
                "/courses",
                async (
                    [FromQuery] Guid? program,
                    [FromQuery] int? studyYear,
                    [FromQuery] int? semesterNo,
                    [FromQuery] string? q,
                    [FromQuery] string? cursor,
                    [FromQuery] int? limit,
                    HttpRequest request,
                    HttpResponse response,
                    [FromServices] Courses courses,
                    CancellationToken ct) =>
                    (await courses.ListAsync(new CourseQuery(program, studyYear, semesterNo, q, cursor, limit), request.QueryString.Value ?? string.Empty, ct))
                        .ToHttpResult(view => ConditionalGet.Respond(request, response, view.ETag, view.Page)))
            .WithName("listCourses")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Lists the courses the caller may read by year of study, semester and code, in pages; answers 304 to a matching If-None-Match.")
            .RequireAuthorization(Policies.CoursesRead)
            .Produces<Page<CourseDto>>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden);

        v1.MapGet(
                "/courses/{id:guid}",
                async (Guid id, HttpRequest request, HttpResponse response, [FromServices] Courses courses, CancellationToken ct) =>
                    (await courses.GetAsync(id, ct)).ToHttpResult(info => ConditionalGet.Respond(request, response, info.ETag, info.Course)))
            .WithName("getCourse")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Reads one course with its entity tag; a course the caller may not read is 404.")
            .RequireAuthorization(Policies.CoursesRead)
            .Produces<CourseDto>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .ProducesProblems(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound);

        v1.MapPost(
                "/courses",
                async ([FromBody] CourseCreate body, HttpResponse response, [FromServices] Courses courses, CancellationToken ct) =>
                    (await courses.CreateAsync(body, ct)).ToHttpResult(info =>
                    {
                        ConcurrencyHeaders.SetETag(response, info.ETag);
                        return TypedResults.Created($"/api/v1/courses/{info.Course.Id}", info.Course);
                    }))
            .WithName("createCourse")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Adds a course to the curriculum of a program the caller manages; a code already used in the program is 409.")
            .RequireAuthorization(Policies.AcademicStructureWrite)
            .WithMetadata(new RequestSizeLimitAttribute(AcademicEndpoints.MaxBodyBytes))
            .Produces<CourseDto>(StatusCodes.Status201Created)
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status409Conflict,
                StatusCodes.Status422UnprocessableEntity);

        v1.MapPatch(
                "/courses/{id:guid}",
                async (Guid id, [FromBody] CoursePatch patch, HttpRequest request, HttpResponse response, [FromServices] Courses courses, CancellationToken ct) =>
                    (await courses.PatchAsync(id, patch, request, ct)).ToHttpResult(
                        info =>
                        {
                            ConcurrencyHeaders.SetETag(response, info.ETag);
                            return TypedResults.Ok(info.Course);
                        },
                        response))
            .WithName("patchCourse")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Changes a course of a program the caller manages; needs the course's If-Match tag (from getCourse or the last write).")
            .RequireAuthorization(Policies.AcademicStructureWrite)
            .WithMetadata(new RequestSizeLimitAttribute(AcademicEndpoints.MaxBodyBytes))
            .Produces<CourseDto>(StatusCodes.Status200OK)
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
