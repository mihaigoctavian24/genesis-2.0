using Microsoft.AspNetCore.Http.HttpResults;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Genesis.Api.Infrastructure.Http;

/// <summary>Builds problem responses with an explicit domain code. Only status, code, detail and field errors leave the process.</summary>
internal static class ProblemResults
{
    public static ProblemHttpResult Problem(
        int status,
        string code,
        string? detail = null,
        IReadOnlyDictionary<string, string[]>? errors = null)
    {
        var problem = new MvcProblemDetails { Status = status, Detail = detail };
        problem.Extensions["code"] = code;
        if (errors is { Count: > 0 })
        {
            problem.Extensions["errors"] = errors;
        }

        return TypedResults.Problem(problem);
    }
}
