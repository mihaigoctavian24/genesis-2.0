using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Calendar.Application;
using Genesis.Contracts.Calendar;
using Genesis.Contracts.Errors;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Calendar.Endpoints;

/// <summary>Routes of the calendar exceptions of a semester.</summary>
internal static class CalendarExceptionEndpoints
{
    public static RouteGroupBuilder MapCalendarExceptionEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet(
                "/semesters/{id:guid}/exceptions",
                async (Guid id, [FromQuery] Guid? faculty, HttpRequest request, HttpResponse response, [FromServices] CalendarExceptions exceptions, CancellationToken ct) =>
                    (await exceptions.ListAsync(id, faculty, ct)).ToHttpResult(view => ConditionalGet.Respond(request, response, view.ETag, view.Exceptions)))
            .WithName("listCalendarExceptions")
            .WithTags(CalendarEndpoints.Tag)
            .WithSummary("Lists the holidays, no-teaching days and make-up days of a semester, optionally those of one faculty and of the whole university; answers 304 to a matching If-None-Match.")
            .Produces<CalendarExceptionDto[]>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json");

        v1.MapPost(
                "/semesters/{id:guid}/exceptions",
                async (Guid id, [FromBody] CalendarExceptionCreate body, [FromServices] CalendarExceptions exceptions, CancellationToken ct) =>
                    (await exceptions.CreateAsync(id, body, ct)).ToHttpResult(created =>
                        TypedResults.Created($"/api/v1/semesters/{id}/exceptions/{created.Id}", created)))
            .WithName("createCalendarException")
            .WithTags(CalendarEndpoints.Tag)
            .WithSummary("Adds a holiday, no-teaching day or make-up day for the university or one faculty; allowed after publication.")
            .RequireAuthorization(Policies.CalendarWrite)
            .WithMetadata(new RequestSizeLimitAttribute(CalendarEndpoints.MaxBodyBytes))
            .Produces<CalendarExceptionDto>(StatusCodes.Status201Created)
            .Produces<GenesisProblem>(StatusCodes.Status400BadRequest, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status409Conflict, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status422UnprocessableEntity, "application/problem+json");

        v1.MapDelete(
                "/semesters/{id:guid}/exceptions/{exceptionId:guid}",
                async (Guid id, Guid exceptionId, [FromServices] CalendarExceptions exceptions, CancellationToken ct) =>
                    (await exceptions.DeleteAsync(id, exceptionId, ct)).ToHttpResult(_ => TypedResults.NoContent()))
            .WithName("deleteCalendarException")
            .WithTags(CalendarEndpoints.Tag)
            .WithSummary("Removes a calendar exception; allowed after publication.")
            .RequireAuthorization(Policies.CalendarWrite)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status409Conflict, "application/problem+json");

        return v1;
    }
}
