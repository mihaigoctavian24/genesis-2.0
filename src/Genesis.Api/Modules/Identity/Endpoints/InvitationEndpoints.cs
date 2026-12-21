using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.RateLimiting;
using Genesis.Api.Modules.Identity.Application;
using Genesis.Contracts;
using Genesis.Contracts.Errors;
using Genesis.Contracts.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Identity.Endpoints;

/// <summary>Routes of the staff invitations.</summary>
internal static class InvitationEndpoints
{
    // 500 rows of an address, a role and two ids stay well below this.
    private const long MaxBodyBytes = 256 * 1024;

    public static RouteGroupBuilder MapInvitationEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapPost("/users/invitations", async ([FromBody] InvitationRequest request, [FromServices] InvitationService invitations, CancellationToken ct) =>
                (await invitations.InviteAsync(request, ct)).ToHttpResult(result => TypedResults.Accepted((string?)null, result)))
            .WithName("inviteUsers")
            .WithTags(MeEndpoints.Tag)
            .WithSummary("Invites one to 500 staff members with their roles; answers per row and sends no e-mail.")
            .RequireAuthorization(Policies.UsersInvite)
            .RequireRateLimiting(RateLimitSetup.AuthSensitive)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes))
            .Produces<InvitationResultDto>(StatusCodes.Status202Accepted)
            .Produces<GenesisProblem>(StatusCodes.Status400BadRequest, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status429TooManyRequests, "application/problem+json");

        v1.MapGet(
                "/users/invitations",
                async ([FromQuery] string? status, [FromQuery] string? cursor, [FromQuery] int? limit, [FromServices] InvitationService invitations, CancellationToken ct) =>
                    (await invitations.ListAsync(status, cursor, limit, ct)).ToHttpResult(page => TypedResults.Ok(page)))
            .WithName("listInvitations")
            .WithTags(MeEndpoints.Tag)
            .WithSummary("Lists invitations, newest first; a faculty secretariat sees only its own.")
            .RequireAuthorization(Policies.UsersInvite)
            .Produces<Page<InvitationDto>>(StatusCodes.Status200OK)
            .Produces<GenesisProblem>(StatusCodes.Status400BadRequest, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status422UnprocessableEntity, "application/problem+json");

        v1.MapPost("/users/invitations/{id:guid}/revoke", async (Guid id, [FromServices] InvitationService invitations, CancellationToken ct) =>
                (await invitations.RevokeAsync(id, ct)).ToHttpResult(_ => TypedResults.NoContent()))
            .WithName("revokeInvitation")
            .WithTags(MeEndpoints.Tag)
            .WithSummary("Revokes a pending invitation; a faculty secretariat may revoke only its own.")
            .RequireAuthorization(Policies.UsersInvite)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status409Conflict, "application/problem+json");

        return v1;
    }
}
