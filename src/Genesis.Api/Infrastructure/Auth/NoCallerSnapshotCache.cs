namespace Genesis.Api.Infrastructure.Auth;

/// <summary>The cache when Redis is not configured: every read goes to the database.</summary>
internal sealed class NoCallerSnapshotCache : ICallerSnapshotCache
{
    public ValueTask<CachedSnapshot> GetAsync(Guid userId, CancellationToken ct) => ValueTask.FromResult(CachedSnapshot.Unavailable);

    public ValueTask SetAsync(CallerSnapshot snapshot, string? version, CancellationToken ct) => ValueTask.CompletedTask;

    public ValueTask RemoveAsync(Guid userId, CancellationToken ct) => ValueTask.CompletedTask;
}
