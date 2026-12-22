using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Idempotency;
using Genesis.Api.Modules.Bookings.Application;
using Genesis.Contracts;
using Genesis.Contracts.Bookings;
using Genesis.Contracts.Errors;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Bookings.Endpoints;

/// <summary>Routes of the bookings of the general secretariat (D-18); a booking writes the commitment registry only through the ledger.</summary>
internal static class BookingEndpoints
{
    private const int MaxBodyBytes = 16 * 1024;

    public static RouteGroupBuilder MapBookingEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet(
                "/bookings",
                async (
                    [FromQuery] string? semester,
                    [FromQuery] Guid? room,
                    [FromQuery] string? kind,
                    [FromQuery] string? status,
                    [FromQuery] string? cursor,
                    [FromQuery] int? limit,
                    [FromServices] BookingService bookings,
                    CancellationToken ct) =>
                    (await bookings.ListAsync(semester, room, kind, status, cursor, limit, ct)).ToHttpResult(page => TypedResults.Ok(page)))
            .WithName("listBookings")
            .WithTags(BookingsEndpoints.Tag)
            .WithSummary("Lists the bookings of a semester (an identifier or current), newest first, filtered by room, kind and status; a hold past its expiry reads as expired; paged with a cursor.")
            .RequireAuthorization(Policies.BookingsRead)
            .Produces<Page<BookingDto>>(StatusCodes.Status200OK)
            .ProducesBookingProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound,
                StatusCodes.Status422UnprocessableEntity);

        v1.MapPost(
                "/bookings",
                async ([FromBody] BookingCreate body, HttpContext http, [FromServices] BookingService bookings, CancellationToken ct) =>
                    (await bookings.CreateAsync(body, IdempotencyContext.From(http), ct))
                        .ToHttpResult(booking => TypedResults.Created($"/api/v1/bookings/{booking.Id}", booking)))
            .WithName("createBooking")
            .WithTags(BookingsEndpoints.Tag)
            .WithSummary("Books a room once or on the weeks of a mask, confirmed or as a hold that lapses at a set instant; the commitments are written under the semester's lock, and an interval already taken is 409 bookings.booking.slot_taken. Honours Idempotency-Key.")
            .RequireAuthorization(Policies.BookingsWrite)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes))
            .WithIdempotency()
            .Produces<BookingDto>(StatusCodes.Status201Created)
            .ProducesBookingProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound,
                StatusCodes.Status409Conflict,
                StatusCodes.Status422UnprocessableEntity,
                StatusCodes.Status503ServiceUnavailable);

        v1.MapGet(
                "/bookings/{id:guid}",
                async (Guid id, [FromServices] BookingService bookings, CancellationToken ct) =>
                    (await bookings.GetAsync(id, ct)).ToHttpResult(booking => TypedResults.Ok(booking)))
            .WithName("getBooking")
            .WithTags(BookingsEndpoints.Tag)
            .WithSummary("Returns a booking with the intervals it takes on its room.")
            .RequireAuthorization(Policies.BookingsRead)
            .Produces<BookingDto>(StatusCodes.Status200OK)
            .ProducesBookingProblems(
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound);

        v1.MapPost(
                "/bookings/{id:guid}/confirm",
                async (Guid id, HttpContext http, [FromServices] BookingService bookings, CancellationToken ct) =>
                    (await bookings.ConfirmAsync(id, IdempotencyContext.From(http), ct)).ToHttpResult(booking => TypedResults.Ok(booking)))
            .WithName("confirmBooking")
            .WithTags(BookingsEndpoints.Tag)
            .WithSummary("Confirms a held booking before its hold lapses; a booking that is not held is 409 bookings.booking.not_held and one whose hold has lapsed is 409 bookings.booking.hold_expired. Honours Idempotency-Key.")
            .RequireAuthorization(Policies.BookingsWrite)
            .WithIdempotency()
            .Produces<BookingDto>(StatusCodes.Status200OK)
            .ProducesBookingProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound,
                StatusCodes.Status409Conflict,
                StatusCodes.Status503ServiceUnavailable);

        v1.MapPost(
                "/bookings/{id:guid}/cancel",
                async (Guid id, HttpContext http, [FromServices] BookingService bookings, CancellationToken ct) =>
                    (await bookings.CancelAsync(id, IdempotencyContext.From(http), ct)).ToHttpResult(booking => TypedResults.Ok(booking)))
            .WithName("cancelBooking")
            .WithTags(BookingsEndpoints.Tag)
            .WithSummary("Cancels a booking and frees the room; cancelling one that is already cancelled or lapsed answers 200 with its state. Honours Idempotency-Key.")
            .RequireAuthorization(Policies.BookingsWrite)
            .WithIdempotency()
            .Produces<BookingDto>(StatusCodes.Status200OK)
            .ProducesBookingProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound,
                StatusCodes.Status503ServiceUnavailable);

        return v1;
    }

    private static RouteHandlerBuilder ProducesBookingProblems(this RouteHandlerBuilder builder, params int[] statuses)
    {
        foreach (var status in statuses)
        {
            builder.Produces<GenesisProblem>(status, "application/problem+json");
        }

        return builder;
    }
}
