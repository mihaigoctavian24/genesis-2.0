using Genesis.Contracts.Errors;

namespace Genesis.Api.Modules.Availability.Endpoints;

/// <summary>Routes of the Availability module under <c>/api/v1</c>.</summary>
public static class AvailabilityEndpoints
{
    internal const string Tag = "Availability";

    /// <summary>Largest body an Availability write accepts: 64 KB.</summary>
    internal const long MaxBodyBytes = 64 * 1024;

    /// <summary>Maps the Availability routes onto the version group.</summary>
    public static RouteGroupBuilder MapAvailabilityEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapTeacherEndpoints();

        return v1;
    }

    /// <summary>Documents the problem responses an Availability route can answer with.</summary>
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
