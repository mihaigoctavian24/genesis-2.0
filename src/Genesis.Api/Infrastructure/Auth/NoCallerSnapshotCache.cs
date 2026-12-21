namespace Genesis.Api.Infrastructure.Auth;

/// <summary>The cache when Redis is not configured: every read goes to the database.</summary>
internal sealed class NoCallerSnapshotCache : ICallerSnapshotCache
{
    public ValueTask<CallerSnapshot?> GetAsync(Guid userId, CancellationToken ct) => ValueTask.FromResult<CallerSnapshot?>(null);

    public ValueTask SetAsync(CallerSnapshot snapshot, CancellationToken ct) => ValueTask.CompletedTask;

    public ValueTask RemoveAsync(Guid userId, CancellationToken ct) => ValueTask.CompletedTask;
}
