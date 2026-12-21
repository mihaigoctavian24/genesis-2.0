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
    public void OnlyTheHealthEndpointsTheInstitutionReadAndTheSignUpHookAreAnonymous()
    {
        var anonymous = Endpoints()
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(e => e.RoutePattern.RawText)
            .Order()
            .ToList();

        anonymous.Should().Equal("/api/v1/auth/hooks/before-user-created", "/api/v1/institution", "/health/live", "/health/ready");
    }

    [Fact]
    public void EveryApiRouteRequiresAuthorizationExceptTheInstitutionReadAndTheSignUpHook()
    {
        var api = Endpoints()
            .Where(e => e.RoutePattern.RawText!.StartsWith("/api/v1", StringComparison.Ordinal))
            .Where(e => !IsInstitutionRead(e) && !IsSignUpHook(e))
            .ToList();

        api.Should().NotBeEmpty();
        api.Should().OnlyContain(e => RequiresAuthorization(e));
    }

    // GET /institution is the one public API read; PUT on the same path still requires authorization.
    private static bool IsInstitutionRead(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains("GET") == true
        && endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == "getInstitution";

    // The identity provider's hook authenticates by signature, not by token.
    private static bool IsSignUpHook(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == "authBeforeUserCreatedHook";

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
