using System.Net;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Genesis.Api.Tests.Auth;

/// <summary>A failed key-set refresh must never take the API down while the cached keys are still valid.</summary>
[Trait("TC", "TC-72")]
public sealed class JwksRefreshTests : IDisposable
{
    private const string MePath = "/api/v1/__test/whoami";

    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly FakeClockFactory _factory;

    public JwksRefreshTests() => _factory = new FakeClockFactory(_time);

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task FailedRefreshAfterExpiryKeepsValidatingWithTheCachedKeys()
    {
        var client = _factory.Client(_factory.Issuer.CreateToken());
        (await client.GetAsync(MePath, TestContext.Current.CancellationToken)).StatusCode.Should().Be(HttpStatusCode.OK);
        _factory.Jwks.RequestCount.Should().Be(1);

        _factory.Jwks.Failing = true;
        _time.Advance(TimeSpan.FromDays(1));

        // The expired cache triggers a background refresh; the request itself is served from the cached keys.
        (await client.GetAsync(MePath, TestContext.Current.CancellationToken)).StatusCode.Should().Be(HttpStatusCode.OK);
        await Manager().BackgroundRefresh;
        _factory.Jwks.RequestCount.Should().Be(2);

        // Within the backoff window nobody fetches again, however many requests arrive.
        for (var i = 0; i < 20; i++)
        {
            (await client.GetAsync(MePath, TestContext.Current.CancellationToken)).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        await Manager().BackgroundRefresh;
        _factory.Jwks.RequestCount.Should().Be(2);

        // After the backoff it retries once, still serving the cached keys while the provider is down.
        _time.Advance(JwksConfigurationManager.DefaultFailureBackoff);
        (await client.GetAsync(MePath, TestContext.Current.CancellationToken)).StatusCode.Should().Be(HttpStatusCode.OK);
        await Manager().BackgroundRefresh;
        _factory.Jwks.RequestCount.Should().Be(3);
    }

    [Fact]
    public async Task RefreshPicksUpTheNewKeySetOnceTheProviderRecovers()
    {
        var client = _factory.Client(_factory.Issuer.CreateToken());
        (await client.GetAsync(MePath, TestContext.Current.CancellationToken)).StatusCode.Should().Be(HttpStatusCode.OK);

        _factory.Jwks.Failing = true;
        _time.Advance(TimeSpan.FromDays(1));
        (await client.GetAsync(MePath, TestContext.Current.CancellationToken)).StatusCode.Should().Be(HttpStatusCode.OK);
        await Manager().BackgroundRefresh;

        _factory.Jwks.Failing = false;
        _time.Advance(JwksConfigurationManager.DefaultFailureBackoff);
        (await client.GetAsync(MePath, TestContext.Current.CancellationToken)).StatusCode.Should().Be(HttpStatusCode.OK);
        await Manager().BackgroundRefresh;

        var configuration = await Manager().GetConfigurationAsync(TestContext.Current.CancellationToken);
        configuration.SigningKeys.Should().Contain(key => key.KeyId == _factory.Issuer.EcKid);
        _factory.Jwks.RequestCount.Should().Be(3);
    }

    [Fact]
    public async Task FirstLoadFailureIsReportedAndRetriedOnTheNextCall()
    {
        var retriever = new CountingRetriever { Fail = true };
        using var manager = new JwksConfigurationManager(
            "https://issuer.test/jwks",
            retriever,
            new HttpDocumentRetriever(),
            TimeSpan.FromMinutes(30),
            TimeSpan.FromMinutes(1),
            _time);

        var first = () => manager.GetConfigurationAsync(TestContext.Current.CancellationToken);
        await first.Should().ThrowAsync<InvalidOperationException>();

        retriever.Fail = false;
        (await manager.GetConfigurationAsync(TestContext.Current.CancellationToken)).Should().NotBeNull();
        retriever.Calls.Should().Be(2);
    }

    private JwksConfigurationManager Manager() =>
        (JwksConfigurationManager)_factory.Services.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(JwtBearerDefaults.AuthenticationScheme).ConfigurationManager!;

    private sealed class FakeClockFactory(TimeProvider time) : GenesisApiFactory
    {
        protected override void ConfigureTestServices(IServiceCollection services) => services.AddSingleton(time);
    }

    private sealed class CountingRetriever : IConfigurationRetriever<OpenIdConnectConfiguration>
    {
        public bool Fail { get; set; }

        public int Calls { get; private set; }

        public Task<OpenIdConnectConfiguration> GetConfigurationAsync(string address, IDocumentRetriever retriever, CancellationToken cancel)
        {
            Calls++;
            return Fail
                ? throw new InvalidOperationException("provider down")
                : Task.FromResult(new OpenIdConnectConfiguration());
        }
    }
}
