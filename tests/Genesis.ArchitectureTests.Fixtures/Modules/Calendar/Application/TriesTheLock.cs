namespace Genesis.ArchitectureTests.Fixtures.Modules.Calendar.Application;

/// <summary>Planted violation: the try form of the transaction-level lock, split across two string literals.</summary>
public class TriesTheLock
{
    public const string Sql = "SELECT pg_try_" + "advisory_xact_lock(1195724371, hashtext($1))";
}
