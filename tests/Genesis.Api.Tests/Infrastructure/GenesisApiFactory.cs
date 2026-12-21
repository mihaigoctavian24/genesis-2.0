using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http.Headers;
using Genesis.Api.Infrastructure.Auth;
using Genesis.TestSupport;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using OpenTelemetry;
using OpenTelemetry.Trace;
using Serilog;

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

    /// <summary>Activities exported by the host, captured in memory.</summary>
    public ConcurrentQueue<Activity> Activities { get; } = new();

    /// <summary>Log events written by the host, captured in memory.</summary>
    public CapturingLogSink Logs { get; } = new();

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

    /// <summary>Whether the test-only endpoints (<c>/api/v1/__test/*</c>) are mapped.</summary>
    protected virtual bool IncludeTestEndpoints => true;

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
            services.AddOpenTelemetry().WithTracing(tracing => tracing.AddProcessor(new SimpleActivityExportProcessor(new ConcurrentActivityExporter(Activities))));
            // preserveStaticLogger keeps this host's sink off the process-wide Log.Logger, which parallel factories would overwrite.
            services.AddSerilog((_, logger) => logger.WithoutRequestQueryStrings().Enrich.FromLogContext().WriteTo.Sink(Logs), preserveStaticLogger: true);
            if (IncludeTestEndpoints)
            {
                services.AddSingleton<IStartupFilter, TestEndpointsStartupFilter>();
            }

            ConfigureTestServices(services);
        });

        // After the host's own registrations: there is no database here, so callers are active accounts with the token's e-mail.
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ICallerSnapshotReader>();
            services.AddScoped<ICallerSnapshotReader, TokenEchoSnapshotReader>();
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
