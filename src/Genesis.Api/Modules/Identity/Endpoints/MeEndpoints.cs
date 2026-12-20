using System.Security.Claims;
using Genesis.Contracts.Errors;
using Genesis.Contracts.Identity;

namespace Genesis.Api.Modules.Identity.Endpoints;

public static class MeEndpoints
{
    public static RouteGroupBuilder MapIdentityEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet("/me", (ClaimsPrincipal user) => new MeDto(Guid.Parse(user.FindFirstValue("sub")!)))
            .WithName("getMe")
            .Produces<MeDto>(StatusCodes.Status200OK)
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .WithTags("Identity")
            .WithSummary("Returns the authenticated caller.");

        return v1;
    }
}
