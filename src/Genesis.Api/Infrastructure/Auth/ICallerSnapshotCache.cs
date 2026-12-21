namespace Genesis.Api.Infrastructure.Auth;

/// <summary>
/// What a cache read found: the snapshot, when a valid one was cached, and the version of the user's cache entry at the
/// moment of the read. A snapshot loaded from the database after this read may be written back only with this version, so
/// an access change committed in between (which moves the version on) is never overwritten by the older state.
/// </summary>
/// <param name="Snapshot">The cached snapshot, or null on a miss.</param>
/// <param name="Version">The version to hand back to <see cref="ICallerSnapshotCache.SetAsync"/>; null when the cache could not be read, in which case nothing may be written.</param>
public readonly record struct CachedSnapshot(CallerSnapshot? Snapshot, string? Version)
{
    /// <summary>A miss that must not be followed by a write.</summary>
    public static CachedSnapshot Unavailable => new(null, null);
}

/// <summary>
/// A short-lived copy of caller snapshots shared between API instances. A failing cache is a miss, never an error for the
/// request. Writes are conditional (cache-aside with a version), so a revocation is never undone by a read that started
/// before it.
/// </summary>
public interface ICallerSnapshotCache
{
    /// <summary>The cached snapshot of the user, if any, and the version a later write must name.</summary>
    ValueTask<CachedSnapshot> GetAsync(Guid userId, CancellationToken ct);

    /// <summary>Stores the snapshot unless the user's entry changed version since the read that returned <paramref name="version"/>.</summary>
    ValueTask SetAsync(CallerSnapshot snapshot, string? version, CancellationToken ct);

    /// <summary>Invalidates the user's entry: moves its version on (so pending writes are refused) and drops the snapshot.</summary>
    ValueTask RemoveAsync(Guid userId, CancellationToken ct);
}
