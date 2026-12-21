using System.Net;
using System.Text.Json;
using Genesis.Api.Tests.Infrastructure;
using Genesis.TestSupport;
using Microsoft.IdentityModel.Tokens;

namespace Genesis.Api.Tests.Auth;

[Trait("TC", "TC-72")]
public sealed class JwtValidationTests : IDisposable
{
    private const string MePath = "/api/v1/__test/whoami";

    private readonly GenesisApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Theory]
    [InlineData(SecurityAlgorithms.EcdsaSha256)]
    [InlineData(SecurityAlgorithms.RsaSha256)]
    public async Task ValidTokenReturnsTheSubject(string algorithm)
    {
        var sub = Guid.NewGuid().ToString();
        var token = _factory.Issuer.CreateToken(subject: sub, algorithm: algorithm);

        var response = await _factory.Client(token).GetAsync(MePath, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        body.RootElement.GetProperty("id").GetString().Should().Be(sub);
    }

    [Fact]
    public async Task TamperedTokenIsRejectedOnlyBecauseOfItsSignature()
    {
        var original = _factory.Issuer.CreateToken();
        var tampered = TestIssuer.Tamper(original);

        // Control: the untampered token is accepted, and the tampered one still carries a UUID subject.
        (await _factory.Client(original).GetAsync(MePath, TestContext.Current.CancellationToken))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        var tamperedSubject = new Microsoft.IdentityModel.JsonWebTokens.JsonWebToken(tampered).Subject;
        Guid.TryParse(tamperedSubject, out _).Should().BeTrue();
        tamperedSubject.Should().NotBe(new Microsoft.IdentityModel.JsonWebTokens.JsonWebToken(original).Subject);

        await AssertUnauthenticated(await _factory.Client(tampered).GetAsync(MePath, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task NonAnonymousSessionIsAccepted()
    {
        var token = _factory.Issuer.CreateToken(extraClaims: new Dictionary<string, object> { ["is_anonymous"] = false });

        var response = await _factory.Client(token).GetAsync(MePath, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task TokenExpiredWithinTheClockSkewIsAccepted()
    {
        // The host and its signing keys are warmed up first, so the 30 s skew is not eaten by the first request's start-up.
        using (var warmUp = await _factory.Client(_factory.Issuer.CreateToken()).GetAsync(MePath, TestContext.Current.CancellationToken))
        {
            warmUp.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var token = _factory.Issuer.CreateToken(expiresIn: TimeSpan.FromSeconds(-15));

        var response = await _factory.Client(token).GetAsync(MePath, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    public static TheoryData<string> InvalidTokenCases() =>
    [
        "wrong-issuer",
        "wrong-audience",
        "expired",
        "not-yet-valid",
        "tampered",
        "hs256",
        "alg-none",
        "no-kid",
        "non-uuid-sub",
        "anonymous",
        "no-token",
    ];

    [Theory]
    [MemberData(nameof(InvalidTokenCases))]
    public async Task InvalidTokenIsRejectedWithAProblem(string scenario)
    {
        var issuer = _factory.Issuer;
        string? token = scenario switch
        {
            "wrong-issuer" => issuer.CreateToken(issuer: "https://evil.example/auth/v1"),
            "wrong-audience" => issuer.CreateToken(audience: "anon"),
            "expired" => issuer.CreateToken(expiresIn: TimeSpan.FromSeconds(-31)),
            "not-yet-valid" => issuer.CreateToken(notBeforeIn: TimeSpan.FromSeconds(60)),
            "tampered" => TestIssuer.Tamper(issuer.CreateToken()),
            "hs256" => issuer.CreateHs256ConfusionToken(),
            "alg-none" => issuer.CreateNoneToken(),
            "no-kid" => issuer.CreateToken(omitKid: true),
            "non-uuid-sub" => issuer.CreateToken(subject: "not-a-uuid"),
            "anonymous" => issuer.CreateToken(extraClaims: new Dictionary<string, object> { ["is_anonymous"] = true }),
            _ => null,
        };

        var response = await _factory.Client(token).GetAsync(MePath, TestContext.Current.CancellationToken);

        await AssertUnauthenticated(response);
    }

    [Fact]
    public async Task KeyRotationIsAcceptedWithoutARestart()
    {
        var client = _factory.Client(null);
        (await client.GetAsync(MePath, TestContext.Current.CancellationToken)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _factory.Client(_factory.Issuer.CreateToken()).GetAsync(MePath, TestContext.Current.CancellationToken))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        _factory.Issuer.RotateKey();
        var token = _factory.Issuer.CreateToken();

        var response = await _factory.Client(token).GetAsync(MePath, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task FiftyValidRequestsFetchTheJwksOnce()
    {
        var client = _factory.Client(_factory.Issuer.CreateToken());

        for (var i = 0; i < 50; i++)
        {
            (await client.GetAsync(MePath, TestContext.Current.CancellationToken)).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        _factory.Jwks.RequestCount.Should().Be(1);
    }

    [Fact]
    public async Task UnknownKidFloodRefreshesTheJwksAtMostOnce()
    {
        for (var i = 0; i < 20; i++)
        {
            var token = _factory.Issuer.CreateToken(kid: Guid.NewGuid().ToString("N"));
            var response = await _factory.Client(token).GetAsync(MePath, TestContext.Current.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        // The initial load plus exactly one rate-limited reload for the unknown kids.
        _factory.Jwks.RequestCount.Should().Be(2);
    }

    private static async Task AssertUnauthenticated(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType.Should().NotBeNull();
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        problem.GetProperty("code").GetString().Should().Be("auth.unauthenticated");
        problem.GetProperty("traceId").GetString().Should().NotBeNullOrWhiteSpace();
    }
}
