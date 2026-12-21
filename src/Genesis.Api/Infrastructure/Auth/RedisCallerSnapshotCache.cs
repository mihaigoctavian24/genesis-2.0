using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using StackExchange.Redis;

namespace Genesis.Api.Infrastructure.Auth;

/// <summary>
/// Snapshots in Redis under <c>genesis:caller:{userId}</c> for at most 60 seconds, with no copy in the process: a change
/// committed on another instance is visible on the user's next request. Every Redis failure is logged (exception type
/// only) and reported as a miss.
/// </summary>
/// <remarks>
/// <para>
/// Cache-aside with a version: next to each snapshot lives <c>genesis:caller-gen:{userId}</c>, a random token replaced by
/// every invalidation. A read returns the token it saw; the write that follows a database load succeeds only while the
/// token is still the same (a <c>WATCH</c>-style conditional transaction). A request that read the old roles just before
/// a revocation committed can therefore never put them back. A stored snapshot also carries the token it was written
/// under and is ignored once the token moved on, so a failed delete does not leave it in force either.
/// </para>
/// <para>
/// Integrity: Redis is not trusted with authorization data. Each entry carries an HMAC-SHA256 over its version and its
/// JSON, keyed with <c>Redis:SnapshotSigningKey</c> (base64, at least 32 bytes, the same on every API instance) or, when
/// that is not set, with a random key of this process (the cache is then not shared between instances). An entry with a
/// wrong MAC is a miss.
/// </para>
/// </remarks>
internal sealed partial class RedisCallerSnapshotCache : ICallerSnapshotCache
{
    internal static readonly TimeSpan Ttl = TimeSpan.FromSeconds(60);

    /// <summary>How long a version token outlives its last change; far longer than any request between its read and its write.</summary>
    internal static readonly TimeSpan VersionTtl = TimeSpan.FromHours(1);

    /// <summary>A failed invalidation is retried in the background, once a second, until any snapshot it covers has expired.</summary>
    internal static readonly TimeSpan RetryWindow = Ttl + TimeSpan.FromSeconds(5);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<RedisCallerSnapshotCache> _logger;
    private readonly byte[] _signingKey;

    public RedisCallerSnapshotCache(IConnectionMultiplexer redis, ILogger<RedisCallerSnapshotCache> logger, byte[]? signingKey = null)
    {
        ArgumentNullException.ThrowIfNull(redis);
        ArgumentNullException.ThrowIfNull(logger);
        if (signingKey is { Length: < 32 })
        {
            throw new ArgumentException("The snapshot signing key needs at least 32 bytes.", nameof(signingKey));
        }

        _redis = redis;
        _logger = logger;
        _signingKey = signingKey ?? RandomNumberGenerator.GetBytes(32);
    }

    internal static string Key(Guid userId) => $"genesis:caller:{userId:D}";

    internal static string VersionKey(Guid userId) => $"genesis:caller-gen:{userId:D}";

    public async ValueTask<CachedSnapshot> GetAsync(Guid userId, CancellationToken ct)
    {
        try
        {
            var values = await _redis.GetDatabase().StringGetAsync([Key(userId), VersionKey(userId)]).WaitAsync(ct);
            var version = values[1].IsNull ? string.Empty : (string)values[1]!;
            if (values[0].IsNullOrEmpty)
            {
                return new CachedSnapshot(null, version);
            }

            var entry = JsonSerializer.Deserialize<Entry>((string)values[0]!, Json);
            if (entry is null || !string.Equals(entry.Version, version, StringComparison.Ordinal))
            {
                return new CachedSnapshot(null, version);
            }

            if (!CryptographicOperations.FixedTimeEquals(Convert.FromBase64String(entry.Mac), Mac(entry.Version, entry.Snapshot)))
            {
                LogBadMac();
                return new CachedSnapshot(null, version);
            }

            var snapshot = JsonSerializer.Deserialize<CallerSnapshot>(entry.Snapshot, Json);
            return new CachedSnapshot(snapshot?.UserId == userId ? snapshot : null, version);
        }
        catch (Exception exception) when (exception is RedisException or JsonException or TimeoutException or FormatException)
        {
            LogCacheFailed("read", exception.GetType().Name);
            return CachedSnapshot.Unavailable;
        }
    }

    public async ValueTask SetAsync(CallerSnapshot snapshot, string? version, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (version is null)
        {
            return;
        }

        try
        {
            var json = JsonSerializer.Serialize(snapshot, Json);
            var entry = JsonSerializer.Serialize(new Entry(version, json, Convert.ToBase64String(Mac(version, json))), Json);
            var transaction = _redis.GetDatabase().CreateTransaction();
            transaction.AddCondition(version.Length == 0
                ? Condition.KeyNotExists(VersionKey(snapshot.UserId))
                : Condition.StringEqual(VersionKey(snapshot.UserId), version));
            _ = transaction.StringSetAsync(Key(snapshot.UserId), entry, Ttl);
            await transaction.ExecuteAsync().WaitAsync(ct);
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException)
        {
            LogCacheFailed("write", exception.GetType().Name);
        }
    }

    public async ValueTask RemoveAsync(Guid userId, CancellationToken ct)
    {
        if (await TryInvalidateAsync(userId, ct))
        {
            return;
        }

        // Reads may work again a moment later; until the invalidation lands, a snapshot cached before the change could be
        // served, so it is retried in the background until every such snapshot has expired anyway.
        _ = Task.Run(() => RetryInvalidateAsync(userId), CancellationToken.None);
    }

    private async Task<bool> TryInvalidateAsync(Guid userId, CancellationToken ct)
    {
        try
        {
            var transaction = _redis.GetDatabase().CreateTransaction();
            _ = transaction.StringSetAsync(VersionKey(userId), Guid.NewGuid().ToString("N"), VersionTtl);
            _ = transaction.KeyDeleteAsync(Key(userId));
            await transaction.ExecuteAsync().WaitAsync(ct);
            return true;
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException or OperationCanceledException)
        {
            LogCacheFailed("delete", exception.GetType().Name);
            return false;
        }
    }

    private async Task RetryInvalidateAsync(Guid userId)
    {
        var deadline = DateTimeOffset.UtcNow + RetryWindow;
        while (DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromSeconds(1));
            if (await TryInvalidateAsync(userId, CancellationToken.None))
            {
                return;
            }
        }

        LogInvalidationAbandoned();
    }

    private byte[] Mac(string version, string snapshotJson) =>
        HMACSHA256.HashData(_signingKey, Encoding.UTF8.GetBytes($"{version}\n{snapshotJson}"));

    [LoggerMessage(Level = LogLevel.Warning, Message = "Caller snapshot cache {Operation} failed ({ExceptionType}); the database is used instead.")]
    private partial void LogCacheFailed(string operation, string exceptionType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A cached caller snapshot failed its integrity check and was ignored.")]
    private partial void LogBadMac();

    [LoggerMessage(Level = LogLevel.Error, Message = "A caller snapshot could not be invalidated while Redis was unreachable; it expires on its own within the cache lifetime.")]
    private partial void LogInvalidationAbandoned();

    /// <summary>What is stored: the version the snapshot was written under, the snapshot's JSON and the MAC of both.</summary>
    private sealed record Entry(string Version, string Snapshot, string Mac);
}
