using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Genesis.Database.Tests.Calendar.Infrastructure;

/// <summary>
/// Authenticates a request from the <c>X-Test-User</c> header (a GUID, carried as the <c>sub</c> claim) with the <c>aal</c> of <c>X-Test-Aal</c> (default <c>aal2</c>) and an <c>email</c> claim. Without the header
/// the result is <c>NoResult</c>, so the fallback policy challenges the request and the API answers 401. Test assembly only.
/// </summary>
internal sealed class TestAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Test";

    public const string UserHeader = "X-Test-User";

    /// <summary>The authentication assurance level of the request: <c>aal1</c> or <c>aal2</c> (the default).</summary>
    public const string AalHeader = "X-Test-Aal";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(UserHeader, out var header) || !Guid.TryParse(header.ToString(), out var userId))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var aal = Request.Headers.TryGetValue(AalHeader, out var aalHeader) ? aalHeader.ToString() : "aal2";
        var identity = new ClaimsIdentity(
            [new Claim("sub", userId.ToString()), new Claim("aal", aal), new Claim("email", $"{userId:N}@example.test")],
            SchemeName);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}
