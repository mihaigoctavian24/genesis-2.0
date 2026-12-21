namespace Genesis.Api.Infrastructure.Auth;

/// <summary>The reader of hosts without a database: nobody is provisioned, so nobody holds a role and role-gated work is denied.</summary>
internal sealed class FailClosedSnapshotReader : ICallerSnapshotReader
{
    public ValueTask<CallerSnapshot> ReadAsync(Guid userId, CancellationToken ct) =>
        ValueTask.FromResult(CallerSnapshot.NotProvisioned(userId));
}
