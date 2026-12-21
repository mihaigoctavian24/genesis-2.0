using System.Diagnostics;
using Genesis.Api.Infrastructure.ProblemDetails;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Genesis.Api.Infrastructure.Auth;

/// <summary>
/// Answers a refusal caused only by a missing second factor with <c>403 auth.mfa_required</c>, so the client can open the
/// second-factor dialog; every other outcome is the framework's own.
/// </summary>
internal sealed class MfaAwareResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        ArgumentNullException.ThrowIfNull(next);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(authorizeResult);

        if (authorizeResult.Forbidden && authorizeResult.AuthorizationFailure is { } failure
            && failure.FailureReasons.Any(r => string.Equals(r.Message, RoleRequirementHandler.MfaRequiredReason, StringComparison.Ordinal)))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            var problem = new MvcProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "A second factor is required",
            };
            problem.Extensions["code"] = ErrorCodes.AuthMfaRequired;
            problem.Extensions["traceId"] = Activity.Current?.TraceId.ToHexString() ?? context.TraceIdentifier;

            await context.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails = problem,
            });
            return;
        }

        await _default.HandleAsync(next, context, policy, authorizeResult);
    }
}
