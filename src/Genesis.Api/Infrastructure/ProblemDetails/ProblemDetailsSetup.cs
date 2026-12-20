using System.Diagnostics;

namespace Genesis.Api.Infrastructure.ProblemDetails;

public static class ProblemDetailsSetup
{
    /// <summary>Registers RFC 9457 problem details where every problem carries <c>code</c>, <c>traceId</c> and <c>instance</c>.</summary>
    public static IServiceCollection AddGenesisProblemDetails(this IServiceCollection services)
    {
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            var problem = context.ProblemDetails;
            var http = context.HttpContext;

            problem.Instance ??= http.Request.Path.Value;
            problem.Extensions["traceId"] = Activity.Current?.TraceId.ToHexString() ?? http.TraceIdentifier;
            if (!problem.Extensions.ContainsKey("code"))
            {
                problem.Extensions["code"] = ErrorCodes.ForStatus(problem.Status ?? http.Response.StatusCode);
            }
        });

        services.AddExceptionHandler<GlobalExceptionHandler>();

        return services;
    }
}
