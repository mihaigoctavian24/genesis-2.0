using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Calendar.Application;
using Genesis.Contracts.Calendar;
using Genesis.Contracts.Errors;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Calendar.Endpoints;

/// <summary>Routes of the academic years.</summary>
internal static class AcademicYearEndpoints
{
    public static RouteGroupBuilder MapAcademicYearEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet("/academic-years", async (HttpRequest request, HttpResponse response, [FromServices] AcademicYearService years, CancellationToken ct) =>
                (await years.ListAsync(ct)).ToHttpResult(view => ConditionalGet.Respond(request, response, view.ETag, view.Years)))
            .WithName("listAcademicYears")
            .WithTags(CalendarEndpoints.Tag)
            .WithSummary("Lists the academic years, newest first; a year whose semesters are all in setup is listed only for the general secretariat and administrators; answers 304 to a matching If-None-Match.")
            .Produces<AcademicYearDto[]>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json");

        v1.MapPost("/academic-years", async ([FromBody] AcademicYearCreate request, [FromServices] AcademicYearService years, CancellationToken ct) =>
                (await years.CreateAsync(request, ct)).ToHttpResult(year => TypedResults.Created($"/api/v1/semesters?academicYear={year.Id}", year)))
            .WithName("createAcademicYear")
            .WithTags(CalendarEndpoints.Tag)
            .WithSummary("Creates an academic year, optionally with its semesters.")
            .RequireAuthorization(Policies.CalendarWrite)
            .WithMetadata(new RequestSizeLimitAttribute(CalendarEndpoints.MaxBodyBytes))
            .Produces<AcademicYearDto>(StatusCodes.Status201Created)
            .Produces<GenesisProblem>(StatusCodes.Status400BadRequest, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status409Conflict, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status422UnprocessableEntity, "application/problem+json");

        return v1;
    }
}
