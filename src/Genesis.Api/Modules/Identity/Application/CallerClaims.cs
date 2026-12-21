using System.Security.Claims;
using System.Text.Json;

namespace Genesis.Api.Modules.Identity.Application;

/// <summary>
/// The only token claims provisioning looks at: the e-mail address and whether the identity provider flagged it as
/// not verified. The provider issues no top-level <c>email_verified</c> claim; the flag, when present, sits in
/// <c>user_metadata</c>. Trust in the address rests on the provider's confirmation setting, which is asserted in the
/// deployment checks, and an explicit <c>false</c> is an extra refusal.
/// </summary>
/// <param name="Email">The e-mail address in the token, not yet normalised.</param>
/// <param name="MetadataSaysUnverified">True when <c>user_metadata.email_verified</c> is the JSON value <c>false</c>.</param>
internal sealed record CallerClaims(string? Email, bool MetadataSaysUnverified)
{
    public static CallerClaims From(ClaimsPrincipal? principal)
    {
        if (principal is null)
        {
            return new CallerClaims(null, false);
        }

        return new CallerClaims(principal.FindFirstValue("email"), IsMarkedUnverified(principal.FindFirstValue("user_metadata")));
    }

    private static bool IsMarkedUnverified(string? userMetadata)
    {
        if (string.IsNullOrWhiteSpace(userMetadata))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(userMetadata);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("email_verified", out var verified)
                && verified.ValueKind == JsonValueKind.False;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
