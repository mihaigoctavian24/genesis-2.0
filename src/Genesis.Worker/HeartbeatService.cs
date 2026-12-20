using System.Diagnostics;

namespace Genesis.Worker;

/// <summary>Periodic liveness signal of the worker process: one structured log line and one activity per tick.</summary>
public sealed partial class HeartbeatService(TimeProvider timeProvider, ILogger<HeartbeatService> logger) : BackgroundService
{
    public static readonly ActivitySource ActivitySource = new("Genesis.Worker");

    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, timeProvider);

        do
        {
            using var activity = ActivitySource.StartActivity("worker.heartbeat");
            var now = timeProvider.GetUtcNow();
            LogHeartbeat(now);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Worker heartbeat {At}")]
    private partial void LogHeartbeat(DateTimeOffset at);
}
