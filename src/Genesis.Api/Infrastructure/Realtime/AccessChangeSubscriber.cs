using Genesis.Api.Infrastructure.Auth;
using StackExchange.Redis;

namespace Genesis.Api.Infrastructure.Realtime;

/// <summary>
/// Listens on <see cref="AccessChangeBus.Channel"/> and closes the real-time connections this instance holds for the user
/// named in each message. A message that is not a user id is ignored; a lost subscription is restored by the connection.
/// </summary>
internal sealed partial class AccessChangeSubscriber(
    IConnectionMultiplexer redis,
    HubConnectionRegistry registry,
    ILogger<AccessChangeSubscriber> logger) : BackgroundService
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await redis.GetSubscriber().SubscribeAsync(AccessChangeBus.Channel, OnMessage);
                return;
            }
            catch (Exception exception) when (exception is RedisException or TimeoutException)
            {
                LogSubscribeFailed(exception.GetType().Name);
                await Task.Delay(RetryDelay, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    private void OnMessage(RedisChannel channel, RedisValue message)
    {
        if (Guid.TryParse((string?)message, out var userId))
        {
            registry.AbortAll(userId);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Subscribing to the access-change channel failed ({ExceptionType}); retrying.")]
    private partial void LogSubscribeFailed(string exceptionType);
}
