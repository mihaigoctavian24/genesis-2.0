using System.Text.Json;
using System.Text.Json.Serialization;
using StackExchange.Redis;

namespace Genesis.Api.Infrastructure.Auth;

/// <summary>
/// Snapshots in Redis under <c>genesis:caller:{userId}</c> for at most 60 seconds, with no copy in the process: a change
/// committed on another instance is visible as soon as the key is deleted. Every Redis failure is logged (exception type
/// only) and reported as a miss.
/// </summary>
internal sealed partial class RedisCallerSnapshotCache(IConnectionMultiplexer redis, ILogger<RedisCallerSnapshotCache> logger)
    : ICallerSnapshotCache
{
    internal static readonly TimeSpan Ttl = TimeSpan.FromSeconds(60);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    internal static string Key(Guid userId) => $"genesis:caller:{userId:D}";

    public async ValueTask<CallerSnapshot?> GetAsync(Guid userId, CancellationToken ct)
    {
        try
        {
            var value = await redis.GetDatabase().StringGetAsync(Key(userId)).WaitAsync(ct);
            return value.IsNullOrEmpty ? null : JsonSerializer.Deserialize<CallerSnapshot>((string)value!, Json);
        }
        catch (Exception exception) when (exception is RedisException or JsonException or TimeoutException)
        {
            LogCacheFailed("read", exception.GetType().Name);
            return null;
        }
    }

    public async ValueTask SetAsync(CallerSnapshot snapshot, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        try
        {
            await redis.GetDatabase().StringSetAsync(Key(snapshot.UserId), JsonSerializer.Serialize(snapshot, Json), Ttl).WaitAsync(ct);
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException)
        {
            LogCacheFailed("write", exception.GetType().Name);
        }
    }

    public async ValueTask RemoveAsync(Guid userId, CancellationToken ct)
    {
        try
        {
            await redis.GetDatabase().KeyDeleteAsync(Key(userId)).WaitAsync(ct);
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException)
        {
            LogCacheFailed("delete", exception.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Caller snapshot cache {Operation} failed ({ExceptionType}); the database is used instead.")]
    private partial void LogCacheFailed(string operation, string exceptionType);
}
