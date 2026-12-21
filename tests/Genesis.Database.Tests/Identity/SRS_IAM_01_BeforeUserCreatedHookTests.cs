using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Genesis.Database.Tests.Identity.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Identity;

/// <summary>
/// SRS-IAM-01 (ADR-0017 §2, TH-04): the identity provider's before-user-created hook is signed, fails closed and decides on
/// the e-mail domain alone, always answering 200 with a JSON body because the provider drops the message of any other status.
/// </summary>
public sealed class SRS_IAM_01_BeforeUserCreatedHookTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Route = "/api/v1/auth/hooks/before-user-created";
    private const string Refusal = "Folosește adresa ta de email a universității (@ura.example sau @stud.ura.example).";

    private readonly string _secret = "v1,whsec_" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
    private TestDatabase _database = null!;
    private IdentityApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CloneAsync(nameof(SRS_IAM_01_BeforeUserCreatedHookTests));
        await ProvisioningSeed.InstitutionAsync(_database);
        _factory = new IdentityApiFactory(_database) { HookSecret = _secret };
    }

    public async ValueTask DisposeAsync()
    {
        _factory.Dispose();
        await _database.DisposeAsync();
    }

    private static string BodyFor(string? email) =>
        email is null ? "{\"user\":{\"phone\":\"+40700000000\"}}" : $"{{\"metadata\":{{}},\"user\":{{\"id\":\"{Guid.NewGuid()}\",\"email\":\"{email}\"}}}}";

    private static HttpRequestMessage Signed(string secret, string body, DateTimeOffset at)
    {
        var id = "msg_" + Guid.NewGuid().ToString("N");
        var timestamp = at.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        var key = Convert.FromBase64String(secret[("v1,whsec_".Length)..]);
        var signature = Convert.ToBase64String(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"{id}.{timestamp}.{body}")));
        var request = new HttpRequestMessage(HttpMethod.Post, Route) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        request.Headers.Add("webhook-id", id);
        request.Headers.Add("webhook-timestamp", timestamp);
        request.Headers.Add("webhook-signature", "v1," + signature);
        return request;
    }

    private async Task<(HttpResponseMessage Response, string Body)> SendAsync(string? email, string? secret = null)
    {
        using var request = Signed(secret ?? _secret, BodyFor(email), _factory.Clock.GetUtcNow());
        var response = await _factory.CreateClient().SendAsync(request, Ct);
        return (response, await response.Content.ReadAsStringAsync(Ct));
    }

    private static string RefusalMessage(string body)
    {
        using var document = JsonDocument.Parse(body);
        var error = document.RootElement.GetProperty("error");
        error.GetProperty("http_code").GetInt32().Should().Be(400);
        return error.GetProperty("message").GetString()!;
    }

    [Fact]
    public async Task An_allowed_domain_gets_200_with_an_empty_json_object()
    {
        var (response, body) = await SendAsync("prof@ura.example");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
        body.Should().Be("{}");
    }

    [Fact]
    public async Task A_student_domain_is_allowed_too()
    {
        var (response, body) = await SendAsync("ana@stud.ura.example");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body.Should().Be("{}");
    }

    [Fact]
    public async Task The_domain_comparison_ignores_case()
    {
        var (_, body) = await SendAsync("Prof@URA.Example");

        body.Should().Be("{}");
    }

    [Fact]
    public async Task A_domain_outside_the_institution_is_refused_with_200_and_the_error_object()
    {
        var (response, body) = await SendAsync("x@outside.invalid");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
        RefusalMessage(body).Should().Be(Refusal);
    }

    [Fact]
    public async Task A_sub_domain_of_an_allowed_domain_is_refused()
    {
        var (_, body) = await SendAsync("x@evil.ura.example");

        RefusalMessage(body).Should().Be(Refusal);
    }

    [Fact]
    public async Task A_look_alike_domain_is_refused()
    {
        var (_, body) = await SendAsync("x@ura.example.evil.test");

        RefusalMessage(body).Should().Be(Refusal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("no-at-sign")]
    [InlineData("@ura.example")]
    public async Task A_missing_or_malformed_address_is_refused(string? email)
    {
        var (response, body) = await SendAsync(email);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        RefusalMessage(body).Should().Be(Refusal);
    }

    [Fact]
    public async Task A_valid_signature_over_a_body_that_is_not_json_is_refused_not_failed()
    {
        using var request = Signed(_secret, "not json at all", _factory.Clock.GetUtcNow());

        var response = await _factory.CreateClient().SendAsync(request, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        RefusalMessage(await response.Content.ReadAsStringAsync(Ct)).Should().Be(Refusal);
    }

    [Fact]
    public async Task A_wrong_secret_answers_401()
    {
        var (response, _) = await SendAsync("prof@ura.example", "v1,whsec_" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Missing_signature_headers_answer_401()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Route) { Content = new StringContent(BodyFor("prof@ura.example"), Encoding.UTF8, "application/json") };

        var response = await _factory.CreateClient().SendAsync(request, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_stale_timestamp_answers_401()
    {
        using var request = Signed(_secret, BodyFor("prof@ura.example"), _factory.Clock.GetUtcNow().AddMinutes(-6));

        var response = await _factory.CreateClient().SendAsync(request, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_body_over_32_KB_answers_413()
    {
        var body = BodyFor("prof@ura.example") + new string(' ', 33 * 1024);
        using var request = Signed(_secret, body, _factory.Clock.GetUtcNow());

        var response = await _factory.CreateClient().SendAsync(request, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
    }

    [Fact]
    public async Task Without_a_configured_secret_the_hook_answers_503()
    {
        using var unconfigured = new IdentityApiFactory(_database);
        using var request = Signed(_secret, BodyFor("prof@ura.example"), unconfigured.Clock.GetUtcNow());

        var response = await unconfigured.CreateClient().SendAsync(request, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task The_hook_ignores_invitations_and_existing_accounts()
    {
        // The same answer for an address that has an account and one that has none: nothing can be probed through the hook.
        var user = Guid.CreateVersion7();
        await IdentitySeed.UserAsync(_database, email: "known@ura.example", id: user);

        var (_, known) = await SendAsync("known@ura.example");
        var (_, unknown) = await SendAsync("unknown@ura.example");

        known.Should().Be(unknown).And.Be("{}");
    }

    [Fact]
    public async Task The_e_mail_address_is_never_logged()
    {
        await SendAsync("secret.person@ura.example");
        await SendAsync("secret.person@outside.invalid");

        _factory.Logs.Lines.Should().NotBeEmpty();
        _factory.Logs.Lines.Should().NotContain(line => line.Contains("secret.person", StringComparison.OrdinalIgnoreCase));
    }
}
