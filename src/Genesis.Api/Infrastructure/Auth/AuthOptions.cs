using System.ComponentModel.DataAnnotations;

namespace Genesis.Api.Infrastructure.Auth;

/// <summary>Identity-provider settings, bound from the <c>Auth</c> section; every value comes from the environment.</summary>
public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    /// <summary>The expected <c>iss</c> of access tokens.</summary>
    [Required, Url]
    public string Issuer { get; set; } = string.Empty;

    /// <summary>Where the provider publishes its signing keys (JWKS).</summary>
    [Required, Url]
    public string JwksUrl { get; set; } = string.Empty;

    /// <summary>The expected <c>aud</c> of access tokens.</summary>
    [Required]
    public string Audience { get; set; } = string.Empty;
}
