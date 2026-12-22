using Genesis.Contracts.Errors;

namespace Genesis.Api.Modules.Academic.Endpoints;

/// <summary>Routes of the Academic module under <c>/api/v1</c>.</summary>
public static class AcademicEndpoints
{
    internal const string Tag = "Academic";

    /// <summary>Largest body an Academic write accepts: 64 KB.</summary>
    internal const long MaxBodyBytes = 64 * 1024;

    /// <summary>Maps the Academic routes onto the version group.</summary>
    public static RouteGroupBuilder MapAcademicEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapFacultyEndpoints();
        v1.MapDepartmentEndpoints();
        v1.MapProgramEndpoints();
        v1.MapGroupEndpoints();
        v1.MapCourseEndpoints();
        v1.MapOfferingEndpoints();
        v1.MapCouplingEndpoints();
        return v1;
    }

    /// <summary>Documents the problem responses an Academic write can answer with.</summary>
    internal static RouteHandlerBuilder ProducesProblems(this RouteHandlerBuilder builder, params int[] statuses)
    {
        ArgumentNullException.ThrowIfNull(builder);
        foreach (var status in statuses)
        {
            builder.Produces<GenesisProblem>(status, "application/problem+json");
        }

        return builder;
    }
}
