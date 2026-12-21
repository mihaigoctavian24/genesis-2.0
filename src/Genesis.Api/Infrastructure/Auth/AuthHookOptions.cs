namespace Genesis.Api.Infrastructure.Auth;

/// <summary>
/// Settings of the identity provider's HTTP hooks, bound from the <c>Auth</c> section. The secret has the form
/// <c>v1,whsec_&lt;base64&gt;</c> and is shared with the identity provider only; empty means the hooks answer 503.
/// </summary>
public sealed class AuthHookOptions
{
    /// <summary>The Standard Webhooks signing secret of the hooks.</summary>
    public string HookSecret { get; set; } = string.Empty;
}
