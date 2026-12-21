using Genesis.Api.Infrastructure.Auth;

namespace Genesis.Api.Tests.Infrastructure;

/// <summary>
/// A caller snapshot reader for hosts without a database: every caller is an active user holding the given roles (none by
/// default), and the reads are counted. Test assembly only.
/// </summary>
internal sealed class StaticSnapshotReader(params string[] roles) : ICallerSnapshotReader
{
    private int _calls;

    public int Calls => Volatile.Read(ref _calls);

    public ValueTask<CallerSnapshot> ReadAsync(Guid userId, CancellationToken ct)
    {
        Interlocked.Increment(ref _calls);
        return ValueTask.FromResult(new CallerSnapshot(
            userId,
            CallerState.Active,
            "static@example.test",
            roles.Select(role => new ScopedRole(role, null, null)).ToArray(),
            [],
            null));
    }
}
