using Genesis.Api.Infrastructure.Auth;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StackExchange.Redis;

namespace Genesis.Api.Infrastructure.Redis;

public static partial class RedisSetup
{
    /// <summary>The connection string name of the Redis instance.</summary>
    public const string ConnectionStringName = "redis";

    /// <summary>
    /// Registers the Redis connection and the caller snapshot cache when <c>ConnectionStrings:redis</c> is configured. The
    /// connection keeps retrying in the background (<c>AbortOnConnectFail = false</c>), so a Redis outage at startup or later
    /// degrades to database reads instead of failing the API. Without the setting the API runs with no cache and says so.
    /// </summary>
    public static IHostApplicationBuilder AddGenesisRedis(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var connectionString = builder.Configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            builder.Services.TryAddSingleton<ICallerSnapshotCache, NoCallerSnapshotCache>();
            builder.Services.AddHostedService<RedisAbsentNotice>();
            return builder;
        }

        var options = ConfigurationOptions.Parse(connectionString);
        options.AbortOnConnectFail = false;

        // While Redis is unreachable a command must fail at once, not wait in the backlog for the timeout: the request
        // goes on with a database read.
        options.BacklogPolicy = BacklogPolicy.FailFast;
        options.AsyncTimeout = 1000;
        options.ConnectTimeout = 2000;
        builder.Services.TryAddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(options));
        var signingKey = SnapshotSigningKey(builder.Configuration[SnapshotSigningKeySetting]);
        builder.Services.TryAddSingleton<ICallerSnapshotCache>(sp => new RedisCallerSnapshotCache(
            sp.GetRequiredService<IConnectionMultiplexer>(),
            sp.GetRequiredService<ILogger<RedisCallerSnapshotCache>>(),
            signingKey));
        return builder;
    }

    /// <summary>
    /// The setting holding the key that signs cached caller snapshots (base64, at least 32 bytes), shared by every API
    /// instance. Optional: without it each process signs with a random key of its own.
    /// </summary>
    public const string SnapshotSigningKeySetting = "Redis:SnapshotSigningKey";

    private static byte[]? SnapshotSigningKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var buffer = new byte[value.Length];
        return Convert.TryFromBase64String(value.Trim(), buffer, out var written) && written >= 32
            ? buffer[..written]
            : throw new InvalidOperationException($"{SnapshotSigningKeySetting} must be base64 for at least 32 bytes.");
    }

    private sealed partial class RedisAbsentNotice(ILogger<RedisAbsentNotice> logger) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken)
        {
            LogAbsent();
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        [LoggerMessage(Level = LogLevel.Warning, Message = "ConnectionStrings:redis is not set; caller snapshots are read from the database on every request.")]
        private partial void LogAbsent();
    }
}
