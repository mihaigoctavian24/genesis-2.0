namespace Genesis.Auth.Tests.Infrastructure;

/// <summary>An account created through the real Auth server: its address, password, current access token and, once enrolled, its authenticator factor.</summary>
public sealed class TestAccount(string email, string password)
{
    public string Email { get; } = email;

    public string Password { get; } = password;

    public string AccessToken { get; set; } = string.Empty;

    public string? FactorId { get; set; }

    /// <summary>The Base32 secret of the enrolled authenticator factor.</summary>
    public string? TotpSecret { get; set; }

    /// <summary>The last 30-second step a code was submitted for; the server refuses a code it has already accepted.</summary>
    public long LastTotpStep { get; set; }
}
