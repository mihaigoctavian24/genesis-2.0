using System.Net;
using Genesis.Api.Tests.Infrastructure;
using Genesis.TestSupport;
using Microsoft.IdentityModel.Tokens;

namespace Genesis.Api.Tests.Auth;

/// <summary>SRS-INT-SW-02: another standard OIDC issuer works by configuration alone.</summary>
public sealed class OidcProviderSwapTests : IDisposable
{
    // The factory owns the second issuer and disposes it with itself; the first one belongs to the test.
    private readonly TestIssuer _second = new("https://other-idp.local/realms/genesis");
    private readonly TestIssuer _first = new();
    private readonly GenesisApiFactory _factory;

    public OidcProviderSwapTests() => _factory = new GenesisApiFactory(_second);

    public void Dispose()
    {
        _factory.Dispose();
        _first.Dispose();
    }

    [Fact]
    public async Task SecondIssuerTokensAreAccepted()
    {
        var token = _second.CreateToken(algorithm: SecurityAlgorithms.RsaSha256);

        var response = await _factory.Client(token).GetAsync("/api/v1/__test/whoami", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ATokenSignedWithTheConfiguredKeysButNamingTheFirstIssuerIsRejected()
    {
        // Only the issuer differs from an accepted token, so the refusal is the issuer check's alone.
        var token = _second.CreateToken(issuer: _first.Issuer, algorithm: SecurityAlgorithms.RsaSha256);

        var response = await _factory.Client(token).GetAsync("/api/v1/__test/whoami", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task FirstIssuerTokensAreRejected()
    {
        var token = _first.CreateToken(algorithm: SecurityAlgorithms.RsaSha256);

        var response = await _factory.Client(token).GetAsync("/api/v1/__test/whoami", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
