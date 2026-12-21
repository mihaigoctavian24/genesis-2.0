using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace Genesis.Api.Infrastructure.Auth;

/// <summary>Satisfied when the caller holds at least one of <see cref="Roles"/>.</summary>
internal sealed class RoleRequirement(params string[] roles) : IAuthorizationRequirement
{
    public IReadOnlyList<string> Roles { get; } = roles;
}

/// <summary>
/// Resolves the caller's roles through <see cref="IRoleReader"/>. Any failure (no usable <c>sub</c>, a lookup that
/// throws) denies; an exception never turns into a 500 and never grants access.
/// </summary>
internal sealed partial class RoleRequirementHandler(IRoleReader reader, ILogger<RoleRequirementHandler> logger)
    : AuthorizationHandler<RoleRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, RoleRequirement requirement)
    {
        if (!Guid.TryParse(context.User.FindFirstValue("sub"), out var userId))
        {
            context.Fail();
            return;
        }

        try
        {
            var cancellation = (context.Resource as HttpContext)?.RequestAborted ?? CancellationToken.None;
            var roles = await reader.GetRolesAsync(userId, cancellation);
            if (roles.Any(role => requirement.Roles.Contains(role, StringComparer.Ordinal)))
            {
                context.Succeed(requirement);
                return;
            }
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
}
