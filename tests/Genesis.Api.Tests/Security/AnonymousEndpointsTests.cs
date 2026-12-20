using Genesis.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Api.Tests.Security;

public sealed class AnonymousEndpointsTests : IDisposable
{
    private readonly GenesisApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public void OnlyTheHealthEndpointsAreAnonymous()
    {
        var anonymous = Endpoints()
            .Where(e => !RequiresAuthorization(e))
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
