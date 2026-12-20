using System.Net.Http.Headers;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Api.Tests.Infrastructure;

/// <summary>Hosts the API in process with an in-process identity provider; no network or Supabase is involved.</summary>
public class GenesisApiFactory : WebApplicationFactory<Program>
{
    public GenesisApiFactory(TestIssuer? issuer = null)
    {
        Issuer = issuer ?? new TestIssuer();
        Jwks = new JwksHandler(Issuer);
    }

    public TestIssuer Issuer { get; }

    public JwksHandler Jwks { get; }

    /// <summary>A client carrying <paramref name="token"/> as a bearer token, or none when null.</summary>
    public HttpClient Client(string? token)
    {
        var client = CreateClient();
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return client;
    }

    /// <summary>Hook for derived factories to add test-only services or endpoints.</summary>
    protected virtual void ConfigureTestServices(IServiceCollection services)
    {
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:Issuer"] = Issuer.Issuer,
                ["Auth:JwksUrl"] = Issuer.JwksUrl,
                ["Auth:Audience"] = TestIssuer.DefaultAudience,
                ["Cors:AllowedOrigins:0"] = "https://web.test",
            }));

        builder.ConfigureServices(services =>
        {
            // Configure (not PostConfigure) so the handler is in place before the bearer options build their backchannel.
            services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
                .Configure(options => options.BackchannelHttpHandler = Jwks);
            ConfigureTestServices(services);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            Issuer.Dispose();
            Jwks.Dispose();
        }
    }
}
