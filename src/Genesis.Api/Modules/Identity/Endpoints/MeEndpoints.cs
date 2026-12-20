using System.Security.Claims;
using Genesis.Contracts.Errors;
using Genesis.Contracts.Identity;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Genesis.Api.Modules.Identity.Endpoints;

public static class MeEndpoints
{
    public static RouteGroupBuilder MapIdentityEndpoints(this RouteGroupBuilder v1)
    {
        // The bearer handler already guarantees a UUID sub; a principal from any other scheme without one is refused.
        v1.MapGet("/me", Results<Ok<MeDto>, UnauthorizedHttpResult> (ClaimsPrincipal user) =>
                Guid.TryParse(user.FindFirstValue("sub"), out var id)
                    ? TypedResults.Ok(new MeDto(id))
                    : TypedResults.Unauthorized())
            .WithName("getMe")
            .Produces<MeDto>(StatusCodes.Status200OK)
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .WithTags("Identity")
            .WithSummary("Returns the authenticated caller.");

        return v1;
    }
}
