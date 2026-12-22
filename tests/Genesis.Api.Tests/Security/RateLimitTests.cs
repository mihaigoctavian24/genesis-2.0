using System.Net;
using System.Text.Json;
using Genesis.Api.Infrastructure.RateLimiting;
using Genesis.Api.Tests.Infrastructure;
using Genesis.TestSupport;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Api.Tests.Security;

/// <summary>D-20 and P12.11: per-user and per-address limits answer 429 problem+json, and forwarded addresses count only from trusted proxies.</summary>
public sealed class RateLimitTests : IDisposable
{
    private const string PeerHeader = "X-Test-Peer";

    private readonly LimitedApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private HttpClient ClientFor(string subject)
    {
        var client = _factory.Client(_factory.Issuer.CreateToken(subject, extraClaims: SupabaseClaims.For($"{subject}@ura.example")));
        return client;
    }

    private static async Task<HttpResponseMessage> GetAsync(HttpClient client, string path, string? peer = null, string? forwardedFor = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (peer is not null)
        {
            request.Headers.Add(PeerHeader, peer);
        }

        if (forwardedFor is not null)
        {
            request.Headers.Add("X-Forwarded-For", forwardedFor);
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TheImportBudgetAllowsItsHourlyQuotaPerUserAndThenAnswers429WithAnHourlyRetryAfter()
    {
        var first = ClientFor("22222222-2222-2222-2222-222222222222");
        for (var i = 0; i < 2; i++)
        {
            (await GetAsync(first, "/api/v1/__rl/imports")).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var limited = await GetAsync(first, "/api/v1/__rl/imports");

        limited.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        var retryAfter = int.Parse(limited.Headers.GetValues("Retry-After").Single(), System.Globalization.CultureInfo.InvariantCulture);
        retryAfter.Should().BeGreaterThan(60, "the imports window is one hour, not the one-minute window of the other policies");
        var other = ClientFor("33333333-3333-3333-3333-333333333333");
        (await GetAsync(other, "/api/v1/__rl/imports")).StatusCode.Should().Be(HttpStatusCode.OK);
        // The one-minute default policy keeps its own, much larger budget for the same user.
        (await GetAsync(first, "/api/v1/__rl/ping")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task TheFourthCallOfOneUserWithinAMinuteAnswers429ButAnotherUserIsUnaffected()
    {
        var first = ClientFor("11111111-1111-1111-1111-111111111111");
        for (var i = 0; i < 3; i++)
        {
            (await GetAsync(first, "/api/v1/__rl/ping")).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var limited = await GetAsync(first, "/api/v1/__rl/ping");

        limited.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        limited.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        using var problem = JsonDocument.Parse(await limited.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        problem.RootElement.GetProperty("code").GetString().Should().Be("rate_limit.exceeded");
        limited.Headers.GetValues("Retry-After").Single().Should().MatchRegex("^[0-9]+$");

        var second = ClientFor("22222222-2222-2222-2222-222222222222");
        (await GetAsync(second, "/api/v1/__rl/ping")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ForwardedAddressesFromATrustedProxyGetSeparateBuckets()
    {
        var client = _factory.CreateClient();
        for (var i = 0; i < 3; i++)
        {
            (await GetAsync(client, "/api/v1/__rl/anon", "10.1.2.3", "198.51.100.1")).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        (await GetAsync(client, "/api/v1/__rl/anon", "10.1.2.3", "198.51.100.1")).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        (await GetAsync(client, "/api/v1/__rl/anon", "10.1.2.3", "198.51.100.2")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("192.0.2.50")]
    [InlineData("::ffff:192.0.2.50")]
    public async Task ForwardedAddressesFromTheOneTrustedProxyAddressGetSeparateBuckets(string proxy)
    {
        var client = _factory.CreateClient();
        for (var i = 0; i < 3; i++)
        {
            (await GetAsync(client, "/api/v1/__rl/anon", proxy, "198.51.100.31")).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        (await GetAsync(client, "/api/v1/__rl/anon", proxy, "198.51.100.31")).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        (await GetAsync(client, "/api/v1/__rl/anon", proxy, "198.51.100.32")).StatusCode.Should().Be(HttpStatusCode.OK);

        // Its neighbour on the same network is not the proxy.
        for (var i = 0; i < 3; i++)
        {
            (await GetAsync(client, "/api/v1/__rl/anon", "192.0.2.51", $"198.51.100.{i + 40}")).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        (await GetAsync(client, "/api/v1/__rl/anon", "192.0.2.51", "198.51.100.49")).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task AForwardedAddressFromAnUntrustedPeerIsIgnored()
    {
        var client = _factory.CreateClient();
        for (var i = 0; i < 3; i++)
        {
            (await GetAsync(client, "/api/v1/__rl/anon", "192.0.2.7", $"198.51.100.{i + 10}")).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        // A fresh X-Forwarded-For each time must not buy a fresh bucket: the peer itself is what counts.
        (await GetAsync(client, "/api/v1/__rl/anon", "192.0.2.7", "198.51.100.99")).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task HealthEndpointsAreNotLimited()
    {
        var client = _factory.CreateClient();
        for (var i = 0; i < 6; i++)
        {
            (await GetAsync(client, "/health/live")).StatusCode.Should().Be(HttpStatusCode.OK);
        }
    }

    [Fact]
    public void ThePoliciesAreAttachedToTheRoutesTheyProtect()
    {
        _ = _factory.Server;
        var endpoints = _factory.Services.GetServices<EndpointDataSource>().SelectMany(d => d.Endpoints).OfType<RouteEndpoint>().ToList();

        PolicyOf(endpoints, "/api/v1/auth/hooks/before-user-created").Should().Be(RateLimitSetup.Hook);
        PolicyOf(endpoints, "/api/v1/institution", "GET").Should().Be(RateLimitSetup.Anon);
        PolicyOf(endpoints, "/api/v1/me", "GET").Should().Be(RateLimitSetup.Default);
        PolicyOf(endpoints, "/health/live").Should().BeNull();
    }

    private static string? PolicyOf(List<RouteEndpoint> endpoints, string route, string? method = null) =>
        endpoints
            .Single(e => e.RoutePattern.RawText == route
                && (method is null || e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains(method) == true))
            .Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;

    private sealed class LimitedApiFactory : GenesisApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RateLimiting:DefaultPerMinute"] = "3",
                    ["RateLimiting:AnonPerMinute"] = "3",
                    ["RateLimiting:ImportsPerHour"] = "2",
                    ["ForwardedHeaders:KnownNetworks:0"] = "10.0.0.0/8",
                    ["ForwardedHeaders:KnownProxies:0"] = "192.0.2.50",
                }));
        }

        protected override void ConfigureTestServices(IServiceCollection services) =>
            services.AddSingleton<IStartupFilter, LimitedRoutesStartupFilter>();
    }

    /// <summary>Lets a test choose the connection address and maps one limited route per policy under <c>/api/v1/__rl</c>.</summary>
    private sealed class LimitedRoutesStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, pipeline) =>
            {
                if (context.Request.Headers.TryGetValue(PeerHeader, out var peer))
                {
                    context.Connection.RemoteIpAddress = IPAddress.Parse(peer.ToString());
                }

                return pipeline(context);
            });
            next(app);
            app.UseEndpoints(endpoints =>
            {
                endpoints.MapGet("/api/v1/__rl/ping", () => Results.Ok()).RequireAuthorization().RequireRateLimiting(RateLimitSetup.Default);
                endpoints.MapGet("/api/v1/__rl/imports", (HttpContext http, ImportRateLimiter imports) => imports.TryAcquire(http) ?? Results.Ok()).RequireAuthorization();
                endpoints.MapGet("/api/v1/__rl/anon", () => Results.Ok()).AllowAnonymous().RequireRateLimiting(RateLimitSetup.Anon);
            });
        };
    }
}
