using System.Diagnostics;
using Genesis.Api.Infrastructure.ProblemDetails;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Genesis.Api.Infrastructure.Auth;

/// <summary>
/// Refuses an authenticated request whose account is not active in the database, or whose token e-mail no longer matches
/// the account's e-mail (changed at the identity provider), before any endpoint runs. The answer is the same for a
/// suspended, a deactivated and a not provisioned account, so it tells nothing about which one it is.
/// </summary>
internal sealed partial class ActiveCallerMiddleware(RequestDelegate next, ILogger<ActiveCallerMiddleware> logger)
{
    private static readonly string[] GatedPrefixes = ["/api/v1", "/hubs"];

    public async Task InvokeAsync(HttpContext context, ICallerContext caller)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(caller);

        if (!IsGated(context))
        {
            await next(context);
            return;
        }

        var snapshot = await caller.GetSnapshotAsync(context.RequestAborted);
        var emailMatches = string.Equals(caller.TokenEmail?.ToLowerInvariant(), snapshot.Email, StringComparison.Ordinal);
        if (snapshot.State == CallerState.Active && emailMatches)
        {
            await next(context);
            return;
        }

        LogRefused(snapshot.State, emailMatches);
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        var problem = new MvcProblemDetails
        {
            Status = StatusCodes.Status403Forbidden,
            Title = "Account not available",
            Detail = "This account cannot use the application. Contact the secretariat.",
        };
        problem.Extensions["code"] = ErrorCodes.IdentityNotProvisioned;
        problem.Extensions["traceId"] = Activity.Current?.TraceId.ToHexString() ?? context.TraceIdentifier;

        await context.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = problem,
        });
    }

    private static bool IsGated(HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated != true
            || context.GetEndpoint()?.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>() is not null)
        {
            return false;
        }

        var path = context.Request.Path;
        return GatedPrefixes.Any(prefix => path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase));
    }

    // The state only: never the e-mail address.
    [LoggerMessage(Level = LogLevel.Information, Message = "Request refused by the active-caller gate (state {State}, e-mail matches {EmailMatches}).")]
    private partial void LogRefused(CallerState state, bool emailMatches);
}

internal static class ActiveCallerMiddlewareExtensions
{
    /// <summary>Adds the active-caller gate; place it after authentication and before authorization.</summary>
    public static IApplicationBuilder UseActiveCallerGate(this IApplicationBuilder app) =>
        app.UseMiddleware<ActiveCallerMiddleware>();
}
