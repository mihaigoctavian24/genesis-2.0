using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Exchange.Application;
using Genesis.Contracts.Errors;
using Genesis.Contracts.Exchange;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Exchange.Endpoints;

/// <summary>Route of the semester dashboard, hosted in Exchange because it reads Calendar, Academic, Spaces and Bookings through their ports.</summary>
public static class DashboardEndpoints
{
    /// <summary>Maps the dashboard route onto the version group.</summary>
    public static RouteGroupBuilder MapDashboardEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet(
                "/semesters/{id}/dashboard",
                async (string id, HttpRequest request, HttpResponse response, [FromServices] SemesterDashboard dashboard, CancellationToken ct) =>
                    await dashboard.GetAsync(id, request, response, ct))
            .WithName("getSemesterDashboard")
            .WithTags(ImportEndpoints.Tag)
            .WithSummary("The command-centre aggregate of a semester (an identifier, or current for the semester in progress or the next one) in one response: the semester and its phase, each faculty's stage, the rooms, and the items that need the general secretariat; the sections without a source yet are empty; answers 304 to a matching If-None-Match.")
            .RequireAuthorization(Policies.SemesterDashboardRead)
            .Produces<SemesterDashboardDto>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json");

        return v1;
    }
}
