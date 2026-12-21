namespace Genesis.ArchitectureTests.Fixtures.Modules.Calendar.Application;

/// <summary>Planted violation: the session-level advisory lock, which outlives the transaction on a pooled connection.</summary>
public class TakesASessionLock
{
    public const string Sql = "SELECT pg_advisory_lock(1195724371, hashtext($1))";
}
