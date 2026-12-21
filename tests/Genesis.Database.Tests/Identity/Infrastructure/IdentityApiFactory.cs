using System.Net.Http.Headers;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Database.Tests.Infrastructure;
using Genesis.TestSupport;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace Genesis.Database.Tests.Identity.Infrastructure;

/// <summary>
/// Hosts the real API in process on a database clone as <c>genesis_api</c> with the real JwtBearer pipeline against an
/// in-process JWKS, the real caller snapshot reader and a real Redis. Only the clock and the issuer's key fetching are
/// replaced. Dispose per test class.
/// </summary>
public sealed class IdentityApiFactory(TestDatabase database, string? redisConnectionString = null) : WebApplicationFactory<Program>
{
    /// <summary>The clock the host uses; tests advance it.</summary>
    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero));

    public TestDatabase Database { get; } = database;

    public TestIssuer Issuer { get; } = new();

    /// <summary>The sign-up hook secret the host is configured with; set before the first request, null leaves it unset.</summary>
    public string? HookSecret { get; set; }

    /// <summary>The web application's address the host is configured with (<c>Web:BaseUrl</c>); null leaves the default.</summary>
    public string? WebBaseUrl { get; set; }

    /// <summary>The response header that names the endpoint the request was routed to, when <see cref="EchoEndpointName"/> is set.</summary>
    public const string EndpointHeader = "X-Test-Endpoint";

    /// <summary>Whether every response says which endpoint served it (<see cref="EndpointHeader"/>); set before the first request.</summary>
    public bool EchoEndpointName { get; set; }

    /// <summary>Every log line the host wrote, formatted with its structured values and exception text.</summary>
    public LogCapture Logs { get; } = new();

    public JwksHandler Jwks => field ??= new JwksHandler(Issuer);

    /// <summary>A client carrying a token of <paramref name="userId"/> with the given e-mail and assurance level.</summary>
    public HttpClient CreateClientFor(Guid userId, string email, string aal = "aal1")
    {
        var client = CreateClient();
        var token = Issuer.CreateToken(userId.ToString(), extraClaims: SupabaseClaims.For(email, aal));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>A client carrying a token without an <c>aal</c> claim.</summary>
    public HttpClient CreateClientWithoutAal(Guid userId, string email)
    {
        var claims = SupabaseClaims.For(email).Where(c => c.Key != "aal").ToDictionary(c => c.Key, c => c.Value);
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            Issuer.CreateToken(userId.ToString(), extraClaims: claims));
        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        // Program registers the modules from the connection string while the builder is still being set up; a host
        // setting is visible at that point.
        builder.UseSetting("ConnectionStrings:genesis", Database.ConnectionString(DatabaseRoles.Api));
        if (redisConnectionString is not null)
        {
            builder.UseSetting("ConnectionStrings:redis", redisConnectionString);
        }

        builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:Issuer"] = Issuer.Issuer,
                ["Auth:JwksUrl"] = Issuer.JwksUrl,
                ["Auth:Audience"] = TestIssuer.DefaultAudience,
                ["Cors:AllowedOrigins:0"] = "https://web.test",
                ["Auth:HookSecret"] = HookSecret,
                ["Web:BaseUrl"] = WebBaseUrl,
            }));


        builder.ConfigureServices(services =>
        {
            // Configure (not PostConfigure) so the handler is in place before the bearer options build their backchannel.
            services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
                .Configure(options => options.BackchannelHttpHandler = Jwks);
        });

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton<IStartupFilter, ProbeStartupFilter>();
            if (EchoEndpointName)
            {
                services.AddSingleton<IStartupFilter, EndpointEchoStartupFilter>();
            }

            // preserveStaticLogger keeps this host's sink off the process-wide Log.Logger, which parallel factories would overwrite.
            services.AddSerilog((_, logger) => logger.WithoutRequestQueryStrings().Enrich.FromLogContext().WriteTo.Sink(Logs), preserveStaticLogger: true);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            Issuer.Dispose();
        }
    }

    internal sealed record RlsProbe(Guid UserId, string[] Roles, Guid[] FacultyIds, string SettingRoles, string SettingFacultyIds, string SettingUserId);

    /// <summary>
    /// Names, on the way out, the endpoint routing chose for the request, so a test can tell a refusal of the endpoint it
    /// meant from the fallback's answer to a path that matched nothing.
    /// </summary>
    private sealed class EndpointEchoStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, pipeline) =>
            {
                context.Response.OnStarting(() =>
                {
                    if (context.GetEndpoint()?.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName is { } name)
                    {
                        context.Response.Headers[EndpointHeader] = name;
                    }

                    return Task.CompletedTask;
                });
                return pipeline(context);
            });
            next(app);
        };
    }

    /// <summary>A test-only endpoint reporting what the request's context and the database session carry.</summary>
    private sealed class ProbeStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.UseEndpoints(endpoints =>
            {
                TestOnlyVersionEndpoint.Map(endpoints);
                endpoints.MapGet(
                "/api/v1/__test/rls",
                async (ICallerContext caller, IRlsContextProvider rls, IUnitOfWork unitOfWork, CancellationToken ct) =>
                {
                    var context = await caller.GetRlsContextAsync(ct);
                    await using var scope = await unitOfWork.BeginAsync(rls.Current, ct);
                    await using var command = new NpgsqlCommand(
                        "SELECT current_setting('genesis.roles'), current_setting('genesis.faculty_ids'), current_setting('genesis.user_id')",
                        scope.Connection,
                        scope.Transaction);
                    await using var reader = await command.ExecuteReaderAsync(ct);
                    await reader.ReadAsync(ct);
                    return Results.Ok(new RlsProbe(
                        caller.UserId,
                        context.Roles.ToArray(),
                        context.FacultyIds.ToArray(),
                        reader.GetString(0),
                        reader.GetString(1),
                        reader.GetString(2)));
                }).RequireAuthorization();
            });
        };
    }
}

/// <summary>Keeps every log event of a test host as text (message, property values and exception), so a test can assert what never gets logged.</summary>
public sealed class LogCapture : ILogEventSink
{
    private readonly List<string> _lines = [];

    public IReadOnlyList<string> Lines
    {
        get
        {
            lock (_lines)
            {
                return [.. _lines];
            }
        }
    }

    public void Emit(LogEvent logEvent)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        var line = logEvent.RenderMessage(System.Globalization.CultureInfo.InvariantCulture)
            + " " + string.Join(' ', logEvent.Properties.Select(p => $"{p.Key}={p.Value}"))
            + (logEvent.Exception is null ? string.Empty : " " + logEvent.Exception);
        lock (_lines)
        {
            _lines.Add(line);
        }
    }
}
