namespace Genesis.Api.Infrastructure.Auth;

/// <summary>
/// A short-lived copy of caller snapshots shared between API instances. A failing cache is a miss, never an error for the request.
/// </summary>
public interface ICallerSnapshotCache
{
    ValueTask<CallerSnapshot?> GetAsync(Guid userId, CancellationToken ct);

    ValueTask SetAsync(CallerSnapshot snapshot, CancellationToken ct);

    ValueTask RemoveAsync(Guid userId, CancellationToken ct);
}
