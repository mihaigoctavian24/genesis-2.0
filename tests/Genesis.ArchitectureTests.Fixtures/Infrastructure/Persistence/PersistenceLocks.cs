namespace Genesis.ArchitectureTests.Fixtures.Infrastructure.Persistence;

/// <summary>
/// The persistence infrastructure may spell the exclusive transaction-level lock (<see cref="Allowed"/>); a shared or
/// session-level form is a planted violation even there (<see cref="SharedSessionLock"/>).
/// </summary>
public static class PersistenceLocks
{
    public const string Allowed = "SELECT pg_advisory_xact_lock($1, hashtext($2))";

    public const string SharedSessionLock = "SELECT pg_advisory_lock_shared($1, hashtext($2))";
}
