namespace Genesis.Api.Infrastructure.Persistence;

/// <summary>Unit-of-work settings, bound from the <c>Persistence</c> section.</summary>
internal sealed class PersistenceOptions
{
    public const string SectionName = "Persistence";

    /// <summary>The default <see cref="LockTimeout"/>.</summary>
    public static readonly TimeSpan DefaultLockTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The longest a unit of work waits for any lock, the semester publish lock included, before PostgreSQL refuses the
    /// statement with <c>55P03</c>. A waiter holds a pooled connection, so the wait is bounded. Zero waits forever.
    /// </summary>
    public TimeSpan LockTimeout { get; set; } = DefaultLockTimeout;

    /// <summary>Whether <see cref="LockTimeout"/> is a value PostgreSQL accepts for <c>lock_timeout</c>.</summary>
    public bool IsValid() => LockTimeout >= TimeSpan.Zero && LockTimeout.TotalMilliseconds <= int.MaxValue;
}
