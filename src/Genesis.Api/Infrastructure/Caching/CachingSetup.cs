using Genesis.Api.Infrastructure.Redis;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using StackExchange.Redis;

namespace Genesis.Api.Infrastructure.Caching;

public static class CachingSetup
{
    /// <summary>Entries of the reference cache live this long in Redis.</summary>
    internal static readonly TimeSpan SharedExpiration = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The in-process copy lives this long; a write on another instance reaches this one at most this late.
    /// </summary>
    internal static readonly TimeSpan LocalExpiration = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Registers the reference-data cache: an in-process cache of 30 seconds and, when <c>ConnectionStrings:redis</c> is set,
    /// a shared one of 10 minutes through the connection of <see cref="RedisSetup"/> under the <c>genesis:ref:</c> prefix.
    /// </summary>
    public static WebApplicationBuilder AddGenesisReferenceCache(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddHybridCache(options =>
        {
            options.MaximumPayloadBytes = 4 * 1024 * 1024;
            options.DefaultEntryOptions = new Microsoft.Extensions.Caching.Hybrid.HybridCacheEntryOptions
            {
                Expiration = SharedExpiration,
                LocalCacheExpiration = LocalExpiration,
            };
        });

        if (!string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString(RedisSetup.ConnectionStringName)))
        {
            builder.Services.AddStackExchangeRedisCache(_ => { });
            builder.Services.AddOptions<RedisCacheOptions>().Configure<IServiceProvider>((options, services) =>
            {
                options.ConnectionMultiplexerFactory = () => Task.FromResult(services.GetRequiredService<IConnectionMultiplexer>());
                options.InstanceName = "genesis:ref:";
            });
        }

        builder.Services.AddSingleton<ReferenceDataCache>();
        return builder;
    }
}
