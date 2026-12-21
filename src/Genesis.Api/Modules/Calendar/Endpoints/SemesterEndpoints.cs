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
                async ([FromQuery] Guid? academicYear, [FromQuery] string? status, [FromServices] SemesterQueries queries, CancellationToken ct) =>
                    (await queries.ListAsync(academicYear, status, ct)).ToHttpResult(list => TypedResults.Ok(list)))
            .WithName("listSemesters")
            .WithTags(CalendarEndpoints.Tag)
            .WithSummary("Lists the semesters the caller may see, optionally of one academic year or status.")
            .Produces<SemesterDto[]>(StatusCodes.Status200OK)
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
                    ConcurrencyHeaders.SetETag(response, ConcurrencyHeaders.ForRow(view.Version));
                    return TypedResults.Ok(view.Semester);
                }))
            .WithName("getSemester")
            .WithTags(CalendarEndpoints.Tag)
            .WithSummary("Returns a semester with its entity tag.")
            .Produces<SemesterDto>(StatusCodes.Status200OK)
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json");

        v1.MapGet("/semesters/{id:guid}/weeks", async (Guid id, [FromServices] SemesterQueries queries, CancellationToken ct) =>
                (await queries.WeeksAsync(id, ct)).ToHttpResult(list => TypedResults.Ok(list)))
            .WithName("listTeachingWeeks")
            .WithTags(CalendarEndpoints.Tag)
            .WithSummary("Lists the teaching weeks of a semester with their parity.")
            .Produces<TeachingWeekDto[]>(StatusCodes.Status200OK)
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json");

        return v1;
    }
}
