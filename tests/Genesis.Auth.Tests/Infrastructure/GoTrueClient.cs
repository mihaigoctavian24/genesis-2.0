using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Genesis.Auth.Tests.Infrastructure;

/// <summary>An answer of the local Auth server: the status and the parsed JSON body (an empty object when the body is empty).</summary>
public sealed record GoTrueResponse(HttpStatusCode Status, JsonElement Body)
{
    public string? Text(string name) =>
        Body.ValueKind == JsonValueKind.Object && Body.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    public bool Has(string name) => Body.ValueKind == JsonValueKind.Object && Body.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null;

    /// <summary>A short text of the status and body, for assertion messages.</summary>
    public string Describe() => $"{(int)Status} {Body.GetRawText()}";
}

/// <summary>Plain HTTP calls to the local Supabase Auth server (GoTrue) through its gateway.</summary>
public sealed class GoTrueClient(HttpClient http)
{
    public Task<GoTrueResponse> SignUpAsync(string email, string password, CancellationToken ct) =>
        SendAsync(HttpMethod.Post, "/signup", new { email, password }, null, ct);

    public Task<GoTrueResponse> RequestCodeAsync(string email, bool createUser, CancellationToken ct) =>
        SendAsync(HttpMethod.Post, "/otp", new { email, create_user = createUser }, null, ct);

    public Task<GoTrueResponse> VerifyAsync(string email, string code, string type, CancellationToken ct) =>
        SendAsync(HttpMethod.Post, "/verify", new { email, token = code, type }, null, ct);

    public Task<GoTrueResponse> PasswordLoginAsync(string email, string password, CancellationToken ct) =>
        SendAsync(HttpMethod.Post, "/token?grant_type=password", new { email, password }, null, ct);

    public Task<GoTrueResponse> RecoverAsync(string email, CancellationToken ct) =>
        SendAsync(HttpMethod.Post, "/recover", new { email }, null, ct);

    public Task<GoTrueResponse> EnrollTotpAsync(string accessToken, string friendlyName, CancellationToken ct) =>
        SendAsync(HttpMethod.Post, "/factors", new { factor_type = "totp", friendly_name = friendlyName }, accessToken, ct);

    public Task<GoTrueResponse> ChallengeAsync(string accessToken, string factorId, CancellationToken ct) =>
        SendAsync(HttpMethod.Post, $"/factors/{factorId}/challenge", new { }, accessToken, ct);

    public Task<GoTrueResponse> VerifyFactorAsync(string accessToken, string factorId, string challengeId, string code, CancellationToken ct) =>
        SendAsync(HttpMethod.Post, $"/factors/{factorId}/verify", new { challenge_id = challengeId, code }, accessToken, ct);

    public Task<GoTrueResponse> UpdatePasswordAsync(string accessToken, string password, CancellationToken ct) =>
        SendAsync(HttpMethod.Put, "/user", new { password }, accessToken, ct);

    /// <summary>A password change confirmed with the code of a reauthentication e-mail.</summary>
    public Task<GoTrueResponse> UpdatePasswordAsync(string accessToken, string password, string nonce, CancellationToken ct) =>
        SendAsync(HttpMethod.Put, "/user", new { password, nonce }, accessToken, ct);

    public Task<GoTrueResponse> UpdateEmailAsync(string accessToken, string email, CancellationToken ct) =>
        SendAsync(HttpMethod.Put, "/user", new { email }, accessToken, ct);

    /// <summary>Asks for the e-mail code that confirms a sensitive change of the signed-in user.</summary>
    public Task<GoTrueResponse> ReauthenticateAsync(string accessToken, CancellationToken ct) =>
        SendAsync(HttpMethod.Get, "/reauthenticate", null, accessToken, ct);

    private async Task<GoTrueResponse> SendAsync(HttpMethod method, string path, object? body, string? accessToken, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, LocalSupabase.AuthUrl + path) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Add("apikey", LocalSupabase.PublishableKey);
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        using var response = await http.SendAsync(request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text);
        return new GoTrueResponse(response.StatusCode, document.RootElement.Clone());
    }
}
