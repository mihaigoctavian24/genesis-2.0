using Genesis.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Api.Tests.Security;

public sealed class AnonymousEndpointsTests : IDisposable
{
    private readonly GenesisApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task AuthenticationIsRequiredByDefault()
    {
        var provider = _factory.Services.GetRequiredService<IAuthorizationPolicyProvider>();

        var fallback = await provider.GetFallbackPolicyAsync();

        fallback.Should().NotBeNull();
        fallback!.Requirements.Should().ContainSingle(r => r is DenyAnonymousAuthorizationRequirement);
    }

    [Fact]
    public async Task UnknownPathOutsideTheApiAlsoRequiresAuthentication()
    {
        var response = await _factory.CreateClient().GetAsync("/not-mapped", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(System.Net.HttpStatusCode.Unauthorized);
    }

    [Fact]
    public void OnlyTheHealthEndpointsAreAnonymous()
    {
        var anonymous = Endpoints()
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(e => e.RoutePattern.RawText)
            .Order()
            .ToList();

        anonymous.Should().Equal("/health/live", "/health/ready");
    }

    [Fact]
    public void EveryApiRouteRequiresAuthorization()
    {
        var api = Endpoints().Where(e => e.RoutePattern.RawText!.StartsWith("/api/v1", StringComparison.Ordinal)).ToList();

        api.Should().NotBeEmpty();
        api.Should().OnlyContain(e => RequiresAuthorization(e));
    }

    private static bool RequiresAuthorization(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<IAuthorizeData>() is not null
        && endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null;

    private List<RouteEndpoint> Endpoints()
    {
        _ = _factory.Server; // build the host so the endpoint data sources exist
        return _factory.Services.GetServices<EndpointDataSource>()
            .SelectMany(d => d.Endpoints)
            .OfType<RouteEndpoint>()
            .ToList();
    }
}
