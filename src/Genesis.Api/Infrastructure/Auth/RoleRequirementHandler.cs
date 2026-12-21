using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace Genesis.Api.Infrastructure.Auth;

/// <summary>Satisfied when the caller holds at least one of <see cref="Roles"/>.</summary>
internal sealed class RoleRequirement(params string[] roles) : IAuthorizationRequirement
{
    public IReadOnlyList<string> Roles { get; } = roles;
}

/// <summary>
/// Resolves the caller's roles through the request's <see cref="ICallerContext"/>, the same instance that builds the
/// row-level-security context, so the roles are read once per request and the authorization decision and
/// <c>genesis.roles</c> always agree. Any failure (no usable <c>sub</c>, a principal other than the request's, a lookup
/// that throws) denies; an exception never turns into a 500 and never grants access. A lookup cancelled because the
/// client went away denies without being logged as an error.
/// </summary>
internal sealed partial class RoleRequirementHandler(ICallerContext caller, ILogger<RoleRequirementHandler> logger)
    : AuthorizationHandler<RoleRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, RoleRequirement requirement)
    {
        if (!Guid.TryParse(context.User.FindFirstValue("sub"), out var userId))
        {
            context.Fail();
            return;
        }

        var cancellation = (context.Resource as HttpContext)?.RequestAborted ?? CancellationToken.None;
        try
        {
            // The caller context reads the request's own principal; a different principal here is not this request's caller.
            if (caller.UserId == userId && await caller.IsInAnyRoleAsync(requirement.Roles, cancellation))
            {
                context.Succeed(requirement);
                return;
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            LogRoleLookupAborted();
        }
#pragma warning disable CA1031 // a failing role lookup must deny, whatever the exception
        catch (Exception exception)
#pragma warning restore CA1031
        {
            // The type only: the message may carry identifiers.
            LogRoleLookupFailed(exception.GetType().Name);
        }

        context.Fail();
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Role lookup failed ({ExceptionType}); access denied.")]
    private partial void LogRoleLookupFailed(string exceptionType);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Role lookup cancelled because the request was aborted; access denied.")]
    private partial void LogRoleLookupAborted();
}
