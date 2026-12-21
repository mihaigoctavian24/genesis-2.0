using System.Net;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Genesis.Api.Tests.Persistence;

public sealed class PersistenceRegistrationTests : IDisposable
{
    // Port 1 refuses immediately; no database is needed.
    private const string UnreachableConnection = "Host=127.0.0.1;Port=1;Database=genesis;Username=genesis_api;Password=unused;Timeout=2;Pooling=false";

    private readonly GenesisApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task WithoutAConnectionStringNoDataAccessIsRegisteredAndReadinessIsHealthy()
    {
        _factory.Services.GetService<IUnitOfWork>().Should().BeNull();
        HealthCheckNames(_factory.Services).Should().NotContain("database");

        var response = await _factory.CreateClient().GetAsync("/health/ready", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task WithAConnectionStringTheUnitOfWorkAndTheReadinessCheckAreRegistered()
    {
        using var configured = _factory.WithWebHostBuilder(builder =>
            builder.UseSetting($"ConnectionStrings:{PersistenceSetup.ConnectionStringName}", UnreachableConnection));

        using var scope = configured.Services.CreateScope();
        scope.ServiceProvider.GetService<IUnitOfWork>().Should().NotBeNull();
        HealthCheckNames(configured.Services).Should().Contain("database");

        var response = await configured.CreateClient().GetAsync("/health/ready", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    }

    private static IEnumerable<string> HealthCheckNames(IServiceProvider services) =>
        services.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations.Select(registration => registration.Name);
}
