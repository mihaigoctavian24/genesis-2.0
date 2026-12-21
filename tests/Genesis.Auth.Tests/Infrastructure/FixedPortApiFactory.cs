using System.Net;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Auth.Tests.Infrastructure;

/// <summary>
/// The real API on a real Kestrel listener at <c>127.0.0.1:5080</c>, so the identity provider's container can call its
/// sign-up hook through <c>host.docker.internal</c>. Access tokens are validated against the local stack's JWKS; the
/// database is a clone of the migrated template, accessed as <c>genesis_api</c>.
/// </summary>
public sealed class FixedPortApiFactory(TestDatabase database, string hookSecret) : WebApplicationFactory<Program>
{
    /// <summary>Starts the listener and checks that it is bound where the identity provider calls.</summary>
    public void Start()
    {
        UseKestrel(options => options.Listen(IPAddress.Loopback, LocalSupabase.ApiPort));
        StartServer();
        var addresses = Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses ?? [];
        if (!addresses.Any(a => a.Contains($":{LocalSupabase.ApiPort}", StringComparison.Ordinal)))
        {
            throw new InvalidOperationException($"The test API is not listening on port {LocalSupabase.ApiPort} (bound: {string.Join(", ", addresses)}).");
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Development: the JWKS of the local stack is plain HTTP, which the production setting refuses.
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:genesis", database.ConnectionString(DatabaseRoles.Api));
        builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:Issuer"] = LocalSupabase.AuthUrl,
                ["Auth:JwksUrl"] = $"{LocalSupabase.AuthUrl}/.well-known/jwks.json",
                ["Auth:Audience"] = "authenticated",
                ["Auth:HookSecret"] = hookSecret,
                ["Cors:AllowedOrigins:0"] = "http://localhost:3000",
            }));
    }
}
