using Genesis.Api.Infrastructure.Redis;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Genesis.Api.Infrastructure.Realtime;

public static partial class RealtimeSetup
{
    /// <summary>
    /// The path of the hub; the access token may travel in the query string on this path only. A browser client on another
    /// origin must connect with <c>withCredentials: false</c> (the API allows no credentialed cross-origin requests) and
    /// the token in <c>accessTokenFactory</c>.
    /// </summary>
    public const string HubPath = "/hubs/genesis";

    /// <summary>
    /// Registers SignalR, the connection registry and, when Redis is configured, the subscriber that closes the connections
    /// of a user whose access changed on another instance. Without Redis only the instance that committed the change closes
    /// them, and the host says so.
    /// </summary>
    public static WebApplicationBuilder AddGenesisRealtime(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddSignalR();
        builder.Services.TryAddSingleton<HubConnectionRegistry>();

        if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString(RedisSetup.ConnectionStringName)))
        {
            builder.Services.AddHostedService<RedisAbsentNotice>();
        }
        else
        {
            builder.Services.AddHostedService<AccessChangeSubscriber>();
        }

        return builder;
    }

    /// <summary>Maps the hub; each endpoint it creates gets an operation id so the access matrix can name it.</summary>
    public static WebApplication MapGenesisHub(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapHub<GenesisHub>(HubPath, options => options.CloseOnAuthenticationExpiration = true)
            .RequireAuthorization()
            .ExcludeFromDescription()
            .Add(builder =>
            {
                if (builder is RouteEndpointBuilder route)
                {
                    var negotiate = (route.RoutePattern.RawText ?? string.Empty).EndsWith("/negotiate", StringComparison.Ordinal);
                    route.Metadata.Add(new EndpointNameMetadata(negotiate ? "genesisHubNegotiate" : "genesisHub"));
                }
            });
        return app;
    }

    private sealed partial class RedisAbsentNotice(ILogger<RedisAbsentNotice> logger) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken)
        {
            LogAbsent();
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        [LoggerMessage(Level = LogLevel.Warning, Message = "ConnectionStrings:redis is not set; a change of access closes real-time connections on this instance only.")]
        private partial void LogAbsent();
    }
}
