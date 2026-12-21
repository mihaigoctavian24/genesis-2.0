using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.Realtime;
using StackExchange.Redis;

namespace Genesis.Api.Infrastructure.Auth;

/// <summary>
/// The entry point a unit of work uses when it changes what a user may do. After the change has committed, the cached
/// snapshot is deleted (a rollback leaves the cache as it was and the next request reads the new roles at once), the user's
/// real-time connections on this instance are closed without waiting for a round trip, and the other instances are told
/// through Redis to do the same.
/// </summary>
internal sealed partial class AccessChangeBus(
    ICallerSnapshotCache cache,
    HubConnectionRegistry connections,
    IServiceProvider services,
    ILogger<AccessChangeBus> logger)
{
    /// <summary>The Redis channel carrying the id (format <c>D</c>) of a user whose access changed.</summary>
    internal static readonly RedisChannel Channel = RedisChannel.Literal("genesis:user-access");

    public void Invalidate(IUnitOfWorkScope scope, Guid userId)
    {
        ArgumentNullException.ThrowIfNull(scope);
        scope.AfterCommit(async ct =>
        {
            try
            {
                // First, so a client that reconnects at once reads the new roles.
                await cache.RemoveAsync(userId, ct);
            }
            finally
            {
                connections.AbortAll(userId);
                await PublishAsync(userId);
            }
        });
    }

    private async ValueTask PublishAsync(Guid userId)
    {
        try
        {
            var redis = services.GetService<IConnectionMultiplexer>();
            if (redis is not null)
            {
                await redis.GetSubscriber().PublishAsync(Channel, userId.ToString("D"));
            }
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException)
        {
            LogPublishFailed(exception.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Publishing the access change failed ({ExceptionType}); connections on other instances stay open until they reconnect or their token expires.")]
    private partial void LogPublishFailed(string exceptionType);
}
