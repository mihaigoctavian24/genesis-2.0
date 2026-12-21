namespace Genesis.TestSupport;

/// <summary>Builds the claim set a Supabase Auth access token carries, for <see cref="TestIssuer.CreateToken"/>.</summary>
public static class SupabaseClaims
{
    /// <summary>
    /// The extra claims of a Supabase access token for <paramref name="email"/>. Verification of the e-mail address
    /// is carried only inside <c>user_metadata</c>; there is no top-level <c>email_verified</c> claim.
    /// </summary>
    public static IReadOnlyDictionary<string, object> For(string email, string aal = "aal1", Guid? sessionId = null)
    {
        var method = aal == "aal2" ? "totp" : "password";
        return new Dictionary<string, object>
        {
            ["aal"] = aal,
            ["email"] = email,
            ["role"] = "authenticated",
            ["session_id"] = (sessionId ?? Guid.NewGuid()).ToString(),
            ["amr"] = new[]
            {
                new Dictionary<string, object>
                {
                    ["method"] = method,
                    ["timestamp"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                },
            },
            ["user_metadata"] = new Dictionary<string, object>
            {
                ["email_verified"] = true,
            },
        };
    }
}
