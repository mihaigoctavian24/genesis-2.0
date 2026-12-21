namespace Genesis.ArchitectureTests.Fixtures.Modules.Calendar.Application;

/// <summary>Planted violation: a module other than the persistence infrastructure that writes the semester lock SQL itself.</summary>
public class TakesTheSemesterLockByHand
{
    public const string Sql = "SELECT pg_advisory_xact_lock(1195724371, hashtext($1))";
}
