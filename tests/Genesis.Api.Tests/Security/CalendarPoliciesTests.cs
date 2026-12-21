using Genesis.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Api.Tests.Security;

/// <summary>
/// Route-metadata proof that the Calendar module is fail-closed (D-30): every route needs a signed-in user, and every route
/// that changes data carries the <c>calendar.write</c> policy. Reads the endpoint table, so no database is involved.
/// </summary>
public sealed class CalendarPoliciesTests : IDisposable
{
    private const string WritePolicy = "calendar.write";

    private static readonly string[] CalendarRoots = ["academic-years", "semesters", "time-grids"];

    private readonly GenesisApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public void EveryCalendarRouteRequiresAuthorizationAndNoneAllowsAnonymous()
    {
        var routes = CalendarRoutes();

        routes.Should().NotBeEmpty();
        routes.Should().OnlyContain(e => e.Metadata.GetMetadata<IAuthorizeData>() != null && e.Metadata.GetMetadata<IAllowAnonymous>() == null);
    }

    [Fact]
    public void EveryNonGetCalendarRouteCarriesTheCalendarWritePolicy()
    {
        var writes = CalendarRoutes().Where(e => !IsRead(e)).ToList();

        writes.Count.Should().BeGreaterThanOrEqualTo(10, because: "years, semesters, weeks, periods, exceptions, phases and grids each have at least one write route");
        writes.Should().OnlyContain(
            e => e.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a => a.Policy == WritePolicy),
            because: "a write route without the policy would be open to any signed-in user");
    }

    [Fact]
    public void TheWriteRoutesCoverEveryCalendarOperationTheAuditTestDrives()
    {
        var writes = CalendarRoutes().Where(e => !IsRead(e)).Select(Describe).Order().ToList();

        writes.Should().Contain(
        [
            "DELETE /api/v1/semesters/{id:guid}/exceptions/{exceptionId:guid}",
            "PATCH /api/v1/semesters/{id:guid}",
            "PATCH /api/v1/time-grids/{id:guid}",
            "POST /api/v1/academic-years",
            "POST /api/v1/semesters",
            "POST /api/v1/semesters/{id:guid}/exceptions",
            "POST /api/v1/time-grids",
            "PUT /api/v1/semesters/{id:guid}/delivery-periods",
            "PUT /api/v1/semesters/{id:guid}/phases",
            "PUT /api/v1/semesters/{id:guid}/weeks",
        ]);
    }

    [Fact]
    public void NoCalendarRouteDeletesATimeGrid()
    {
        CalendarRoutes().Where(e => e.RoutePattern.RawText!.Contains("time-grids", StringComparison.Ordinal))
            .Should().OnlyContain(e => !HttpMethods(e).Contains("DELETE"));
    }

    private static bool IsRead(RouteEndpoint endpoint) => HttpMethods(endpoint).All(m => m is "GET" or "HEAD" or "OPTIONS");

    private static IReadOnlyList<string> HttpMethods(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [];

    private static string Describe(RouteEndpoint endpoint) => $"{string.Join(',', HttpMethods(endpoint))} {endpoint.RoutePattern.RawText}";

    private List<RouteEndpoint> CalendarRoutes()
    {
        _ = _factory.Server; // build the host so the endpoint data sources exist
        return [.. _factory.Services.GetServices<EndpointDataSource>()
            .SelectMany(d => d.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(e => IsCalendar(e.RoutePattern.RawText!))];
    }

    private static bool IsCalendar(string route)
    {
        const string prefix = "/api/v1/";
        return route.StartsWith(prefix, StringComparison.Ordinal)
            && CalendarRoots.Contains(route[prefix.Length..].Split('/')[0], StringComparer.Ordinal);
    }
}
