using System.Security.Claims;
using Genesis.Contracts.Identity;

namespace Genesis.Api.Modules.Identity.Endpoints;

public static class MeEndpoints
{
    public static RouteGroupBuilder MapIdentityEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet("/me", (ClaimsPrincipal user) => new MeDto(Guid.Parse(user.FindFirstValue("sub")!)))
            .WithName("getMe")
            .Produces<MeDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        return v1;
    }
}
