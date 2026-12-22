using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Calendar.Application;
using Genesis.Contracts.Calendar;
using Genesis.Contracts.Errors;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Calendar.Endpoints;

/// <summary>Routes of the semesters and their teaching weeks.</summary>
internal static class SemesterEndpoints
{
    public static RouteGroupBuilder MapSemesterEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet(
                "/semesters",
                async (
                    [FromQuery] Guid? academicYear,
                    [FromQuery] string? status,
                    HttpRequest request,
                    HttpResponse response,
                    [FromServices] SemesterQueries queries,
                    CancellationToken ct) =>
                    (await queries.ListAsync(academicYear, status, ct)).ToHttpResult(view => ConditionalGet.Respond(request, response, view.ETag, view.Semesters)))
            .WithName("listSemesters")
            .WithTags(CalendarEndpoints.Tag)
            .WithSummary("Lists the semesters the caller may see, optionally of one academic year or status; answers 304 to a matching If-None-Match.")
            .Produces<SemesterDto[]>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status422UnprocessableEntity, "application/problem+json");

        v1.MapPost("/semesters", async ([FromBody] SemesterCreate request, [FromServices] SemesterService semesters, CancellationToken ct) =>
                (await semesters.CreateAsync(request, ct)).ToHttpResult(semester => TypedResults.Created($"/api/v1/semesters/{semester.Id}", semester)))
            .WithName("createSemester")
            .WithTags(CalendarEndpoints.Tag)
            .WithSummary("Creates a semester with its proposed teaching weeks and default periods.")
            .RequireAuthorization(Policies.CalendarWrite)
            .WithMetadata(new RequestSizeLimitAttribute(CalendarEndpoints.MaxBodyBytes))
            .Produces<SemesterDto>(StatusCodes.Status201Created)
            .Produces<GenesisProblem>(StatusCodes.Status400BadRequest, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status409Conflict, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status422UnprocessableEntity, "application/problem+json");

        v1.MapGet("/semesters/{id:guid}", async (Guid id, HttpResponse response, [FromServices] SemesterQueries queries, CancellationToken ct) =>
                (await queries.GetAsync(id, ct)).ToHttpResult(view =>
                {
                    // The tag is the row version the PATCH needs. The body also carries the week count, which a change of the
                    // weeks alters without touching the row, so this resource is not offered a 304.
                    ConcurrencyHeaders.SetETag(response, ConcurrencyHeaders.ForRow(view.Semester.Id, view.Version));
                    return TypedResults.Ok(view.Semester);
                }))
            .WithName("getSemester")
            .WithTags(CalendarEndpoints.Tag)
            .WithSummary("Returns a semester with its entity tag.")
            .Produces<SemesterDto>(StatusCodes.Status200OK)
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json");

        v1.MapPatch(
                "/semesters/{id:guid}",
                async (Guid id, [FromBody] SemesterPatch patch, HttpRequest request, HttpResponse response, [FromServices] SemesterUpdate update, CancellationToken ct) =>
                    (await update.PatchAsync(id, patch, request, ct)).ToHttpResult(
                        updated =>
                        {
                            ConcurrencyHeaders.SetETag(response, updated.ETag);
                            return TypedResults.Ok(updated.Semester);
                        },
                        response))
            .WithName("updateSemester")
            .WithTags(CalendarEndpoints.Tag)
            .WithSummary("Opens a semester for planning (setup to planning) or moves its first or last day; needs If-Match.")
            .RequireAuthorization(Policies.CalendarWrite)
            .WithMetadata(new RequestSizeLimitAttribute(CalendarEndpoints.MaxBodyBytes))
            .Produces<SemesterDto>(StatusCodes.Status200OK)
            .Produces<GenesisProblem>(StatusCodes.Status400BadRequest, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status409Conflict, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status412PreconditionFailed, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status428PreconditionRequired, "application/problem+json");

        v1.MapGet("/semesters/{id:guid}/weeks", async (Guid id, HttpRequest request, HttpResponse response, [FromServices] SemesterQueries queries, CancellationToken ct) =>
                (await queries.WeeksAsync(id, ct)).ToHttpResult(view => ConditionalGet.Respond(request, response, view.ETag, view.Weeks)))
            .WithName("listTeachingWeeks")
            .WithTags(CalendarEndpoints.Tag)
            .WithSummary("Lists the teaching weeks of a semester with their parity; answers 304 to a matching If-None-Match.")
            .Produces<TeachingWeekDto[]>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json");

        v1.MapPut(
                "/semesters/{id:guid}/weeks",
                async (Guid id, [FromBody] TeachingWeekUpdate[] body, HttpRequest request, HttpResponse response, [FromServices] TeachingWeeksUpdate update, CancellationToken ct) =>
                    (await update.ReplaceAsync(id, body, request, ct)).ToHttpResult(
                        view =>
                        {
                            ConcurrencyHeaders.SetETag(response, view.ETag);
                            return TypedResults.Ok(view.Weeks);
                        },
                        response))
            .WithName("replaceTeachingWeeks")
            .WithTags(CalendarEndpoints.Tag)
            .WithSummary("Replaces the Mondays of the teaching weeks (1 to 63); needs If-Match and is refused once a timetable is published.")
            .RequireAuthorization(Policies.CalendarWrite)
            .WithMetadata(new RequestSizeLimitAttribute(CalendarEndpoints.MaxBodyBytes))
            .Produces<TeachingWeekDto[]>(StatusCodes.Status200OK)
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
