using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Calendar.Application;
using Genesis.Contracts.Calendar;
using Genesis.Contracts.Errors;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Calendar.Endpoints;

/// <summary>Routes of the delivery periods of a semester.</summary>
internal static class DeliveryPeriodEndpoints
{
    public static RouteGroupBuilder MapDeliveryPeriodEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet(
                "/semesters/{id:guid}/delivery-periods",
                async (Guid id, HttpResponse response, [FromServices] DeliveryPeriodsUpdate periods, CancellationToken ct) =>
                    (await periods.ListAsync(id, ct)).ToHttpResult(view =>
                    {
                        ConcurrencyHeaders.SetETag(response, view.ETag);
                        return TypedResults.Ok(view.Periods);
                    }))
            .WithName("listDeliveryPeriods")
            .WithTags(CalendarEndpoints.Tag)
            .WithSummary("Lists the delivery periods of a semester with their week masks and weeks.")
            .Produces<DeliveryPeriodDto[]>(StatusCodes.Status200OK)
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json");

        v1.MapPut(
                "/semesters/{id:guid}/delivery-periods",
                async (Guid id, [FromBody] DeliveryPeriodInput[] body, HttpRequest request, HttpResponse response, [FromServices] DeliveryPeriodsUpdate update, CancellationToken ct) =>
                    (await update.ReplaceAsync(id, body, request, ct)).ToHttpResult(
                        view =>
                        {
                            ConcurrencyHeaders.SetETag(response, view.ETag);
                            return TypedResults.Ok(view.Periods);
                        },
                        response))
            .WithName("replaceDeliveryPeriods")
            .WithTags(CalendarEndpoints.Tag)
            .WithSummary("Replaces the delivery periods other than FULL from their weeks; needs If-Match and is refused once a timetable is published.")
            .RequireAuthorization(Policies.CalendarWrite)
            .WithMetadata(new RequestSizeLimitAttribute(CalendarEndpoints.MaxBodyBytes))
            .Produces<DeliveryPeriodDto[]>(StatusCodes.Status200OK)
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
