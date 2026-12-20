using System.Net;
using Genesis.Api.Tests.Infrastructure;

namespace Genesis.Api.Tests.Observability;

public sealed class HealthTests : IDisposable
{
    private readonly GenesisApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task ReadinessLoadsTheSigningKeysAndAnswersWithTheStatusOnly()
    {
        var response = await _factory.CreateClient().GetAsync("/health/ready", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Be("Healthy");
        _factory.Jwks.RequestCount.Should().Be(1);
    }

    [Fact]
    public async Task ReadinessFailsWithoutDetailWhenTheKeysCannotBeLoaded()
    {
        _factory.Jwks.Failing = true;

        var response = await _factory.CreateClient().GetAsync("/health/ready", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Be("Unhealthy");
    }

    [Fact]
    public async Task LivenessDoesNotDependOnTheIssuer()
    {
        _factory.Jwks.Failing = true;

        var response = await _factory.CreateClient().GetAsync("/health/live", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Be("Healthy");
        _factory.Jwks.RequestCount.Should().Be(0);
    }
}
