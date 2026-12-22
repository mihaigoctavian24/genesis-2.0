using Microsoft.AspNetCore.Http.HttpResults;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Genesis.Api.Infrastructure.Http;

/// <summary>
/// Builds problem responses with an explicit domain code. Only status, code, detail, field errors and the named
/// <c>params</c> leave the process.
/// </summary>
internal static class ProblemResults
{
    /// <param name="status">HTTP status of the response.</param>
    /// <param name="code">Stable machine-readable code from <c>ErrorCodes</c>.</param>
    /// <param name="detail">Human-readable explanation.</param>
    /// <param name="errors">Field-level messages keyed by field path.</param>
    /// <param name="parameters">
    /// Named values the interface puts into the message (the <c>params</c> member). Domain identifiers only: a row, a column,
    /// a room or period code, an interval. Never an e-mail address, a name or any other personal data.
    /// </param>
    public static ProblemHttpResult Problem(
        int status,
        string code,
        string? detail = null,
        IReadOnlyDictionary<string, string[]>? errors = null,
        IReadOnlyDictionary<string, string>? parameters = null)
    {
        var problem = new MvcProblemDetails { Status = status, Detail = detail };
        problem.Extensions["code"] = code;
        if (errors is { Count: > 0 })
        {
            problem.Extensions["errors"] = errors;
        }

        if (parameters is { Count: > 0 })
        {
            problem.Extensions["params"] = parameters;
        }

        return TypedResults.Problem(problem);
    }
}
