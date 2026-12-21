using System.Net;
using Genesis.Api.Tests.Infrastructure;

namespace Genesis.Api.Tests.Security;

public sealed class CorsTests : IDisposable
{
    private readonly GenesisApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private async Task<HttpResponseMessage> Preflight(string origin)
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/v1/me");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "GET");
        request.Headers.Add("Access-Control-Request-Headers", "authorization");
        return await _factory.CreateClient().SendAsync(request, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ConfiguredOriginIsAllowedWithoutCredentials()
    {
        var response = await Preflight("https://web.test");

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        response.Headers.GetValues("Access-Control-Allow-Origin").Should().ContainSingle().Which.Should().Be("https://web.test");
        response.Headers.Contains("Access-Control-Allow-Credentials").Should().BeFalse();
    }

    [Fact]
    public async Task UnknownOriginGetsNoAllowOriginHeader()
    {
        var response = await Preflight("https://evil.test");

        response.Headers.Contains("Access-Control-Allow-Origin").Should().BeFalse();
    }

    [Fact]
    public async Task TheSignalRNegotiateHeadersAreAllowedForTheConfiguredOrigin()
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, "/hubs/genesis/negotiate");
        request.Headers.Add("Origin", "https://web.test");
        request.Headers.Add("Access-Control-Request-Method", "POST");
        // What the browser client of @microsoft/signalr sends on negotiate (FetchHttpClient adds X-Requested-With).
        request.Headers.Add("Access-Control-Request-Headers", "x-requested-with, x-signalr-user-agent, authorization");

        var response = await _factory.CreateClient().SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        response.Headers.GetValues("Access-Control-Allow-Origin").Should().ContainSingle().Which.Should().Be("https://web.test");
        response.Headers.GetValues("Access-Control-Allow-Headers").Single()
            .Split(',', StringSplitOptions.TrimEntries)
            .Should().Contain(["X-Requested-With", "X-SignalR-User-Agent", "Authorization"]);

        // No credentials: the web client connects with withCredentials: false.
        response.Headers.Contains("Access-Control-Allow-Credentials").Should().BeFalse();
    }

    [Fact]
    public async Task TheSignalRNegotiateHeadersAreNotAllowedForAnUnknownOrigin()
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, "/hubs/genesis/negotiate");
        request.Headers.Add("Origin", "https://evil.test");
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "x-signalr-user-agent");

        var response = await _factory.CreateClient().SendAsync(request, TestContext.Current.CancellationToken);

        response.Headers.Contains("Access-Control-Allow-Origin").Should().BeFalse();
    }

    [Fact]
    public async Task CorrelationIdIsExposedToBrowsers()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.Add("Origin", "https://web.test");

        var response = await _factory.CreateClient().SendAsync(request, TestContext.Current.CancellationToken);

        response.Headers.GetValues("Access-Control-Expose-Headers").Single()
            .Split(',', StringSplitOptions.TrimEntries)
            .Should().Contain(["X-Correlation-Id", "ETag", "Retry-After", "Location"]);
    }
}
