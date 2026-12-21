using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Caching;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace Genesis.Database.Tests.Registry.Infrastructure;

/// <summary>
/// The host of the API tests of the data registry: the real API in process on a cloned test database, connected as
/// <c>genesis_api</c>, optionally with a real Redis (<paramref name="redisConnectionString"/>) so the reference cache has
/// both levels. Identity comes from the
/// <c>X-Test-User</c> header, roles from <c>X-Test-Roles</c> and time from <see cref="Clock"/>. Everything else, including
/// the fallback authorization policy and the calendar write policy, is the production configuration.
/// </summary>
public sealed class RegistryApiFactory(TestDatabase database, string? redisConnectionString = null, string lockTimeout = "") : WebApplicationFactory<Program>
{
    /// <summary>The clock the host uses; tests advance it.</summary>
    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero));

    /// <summary>The database clone the host is connected to.</summary>
    public TestDatabase Database { get; } = database;

    /// <summary>
    /// Drops the reference-data cache entries under <paramref name="tags"/>, as the commit of a write on another instance would
    /// for this one; for tests that change rows with SQL behind the API's back.
    /// </summary>
    public async Task InvalidateReferenceDataAsync(params string[] tags) =>
        await Services.GetRequiredService<ReferenceDataCache>().InvalidateAsync(tags, CancellationToken.None);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        // Program decides whether to register the modules from the connection string while the builder is still being
        // set up, before the in-memory configuration below reaches it; a host setting is visible at that point.
        builder.UseSetting("ConnectionStrings:genesis", Database.ConnectionString(DatabaseRoles.Api));
        if (redisConnectionString is not null)
        {
            builder.UseSetting("ConnectionStrings:redis", redisConnectionString);
        }

        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            var settings = new Dictionary<string, string?>
            {
                ["ConnectionStrings:genesis"] = Database.ConnectionString(DatabaseRoles.Api),
                ["Auth:Issuer"] = "https://issuer.test",
                ["Auth:JwksUrl"] = "https://issuer.test/.well-known/jwks.json",
                ["Auth:Audience"] = "authenticated",
                ["Cors:AllowedOrigins:0"] = "https://web.test",
            };
            if (lockTimeout.Length > 0)
            {
                settings["Persistence:LockTimeout"] = lockTimeout;
            }

            configuration.AddInMemoryCollection(settings);
        });

        builder.ConfigureTestServices(services =>
        {
            // The header scheme authenticates; the bearer scheme keeps answering challenges, so a missing identity gets
            // the production 401 problem document.
            services.AddAuthentication(options =>
                {
                    options.DefaultScheme = TestAuthHandler.SchemeName;
                    options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                    options.DefaultChallengeScheme = Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerDefaults.AuthenticationScheme;
                })
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });

            services.RemoveAll<ICallerSnapshotReader>();
            services.AddScoped<ICallerSnapshotReader, HeaderSnapshotReader>();

            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);

            services.AddSingleton<IStartupFilter, CallerProbeStartupFilter>();
        });
    }

    /// <summary>A test-only endpoint that reports what the host's caller context resolves for a request.</summary>
    private sealed class CallerProbeStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.UseEndpoints(endpoints => endpoints.MapGet(
                "/api/v1/__test/caller",
                async (ICallerContext caller, CancellationToken ct) =>
                {
                    var context = await caller.GetRlsContextAsync(ct);
                    return Results.Ok(new CallerProbe(caller.UserId, context.Roles.ToArray()));
                }).RequireAuthorization());
        };
    }

    internal sealed record CallerProbe(Guid UserId, string[] Roles);
}
