using Genesis.Api.Infrastructure.Persistence;

namespace Genesis.Api.Infrastructure.Auth;

/// <summary>
/// The entry point a unit of work uses when it changes what a user may do. The cached snapshot is deleted only after the
/// change has committed, so a rollback leaves the cache as it was and the next request reads the new roles at once.
/// </summary>
internal sealed class AccessChangeBus(ICallerSnapshotCache cache)
{
    public void Invalidate(IUnitOfWorkScope scope, Guid userId)
    {
        ArgumentNullException.ThrowIfNull(scope);
        scope.AfterCommit(ct => cache.RemoveAsync(userId, ct));
    }
}
