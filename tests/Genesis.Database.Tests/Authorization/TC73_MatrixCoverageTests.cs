using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Database.Tests.Authorization;

/// <summary>
/// D-23, T-04-45: the access contract is complete. Every endpoint the production app registers has a row in
/// <c>authorization-matrix.yaml</c>, and every row names an endpoint that exists, so a new route cannot go live without
/// someone deciding what each role may do with it.
/// </summary>
public sealed class TC73_MatrixCoverageTests(MatrixFixtures fixtures) : IClassFixture<MatrixFixtures>
{
    // Routes the test host adds for its own probes; the production app does not have them.
    private const string TestOnlySegment = "/__test/";

    private List<RouteEndpoint> ProductionEndpoints()
    {
        _ = fixtures.Factory.Server; // build the host so the endpoint data sources exist
        return [.. fixtures.Factory.Services.GetServices<EndpointDataSource>()
            .SelectMany(d => d.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(e => !(e.RoutePattern.RawText ?? string.Empty).Contains(TestOnlySegment, StringComparison.Ordinal))];
    }

    [Fact]
    public void Every_production_endpoint_has_an_operation_id()
    {
        var unnamed = ProductionEndpoints()
            .Where(e => e.Metadata.GetMetadata<IEndpointNameMetadata>() is null)
            .Select(e => e.RoutePattern.RawText)
            .Order(StringComparer.Ordinal)
            .ToList();

        unnamed.Should().BeEmpty(because: "every endpoint needs .WithName(...) so the matrix can name it");
    }

    [Fact]
    public void Every_endpoint_has_a_row_and_every_row_has_an_endpoint()
    {
        var registered = ProductionEndpoints()
            .Select(e => e.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        var rows = AuthorizationMatrix.LoadFile().Select(e => e.Id).ToHashSet(StringComparer.Ordinal);

        registered.Except(rows).Order(StringComparer.Ordinal).Should().BeEmpty(because: "these endpoints have no row in authorization-matrix.yaml");
        rows.Except(registered).Order(StringComparer.Ordinal).Should().BeEmpty(because: "these rows name no registered endpoint");
    }

    [Fact]
    public void Every_row_covers_the_roles_the_matrix_knows_and_anonymous()
    {
        var gaps = AuthorizationMatrix.LoadFile()
            .Where(e => !AuthorizationMatrix.Roles.All(role => e.Cases.Any(c => c.Role == role)))
            .Select(e => e.Id)
            .ToList();

        gaps.Should().BeEmpty(because: "each endpoint states an outcome for every role, anonymous included");
    }
}
