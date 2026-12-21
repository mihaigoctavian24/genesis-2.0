using Genesis.ArchitectureTests.Fixtures.Modules.Bookings.Domain;

namespace Genesis.ArchitectureTests.Fixtures.Modules.Timetabling.Domain;

/// <summary>Planted violation: a module other than Bookings that names the commitment table and uses its entity.</summary>
public class TouchesCommitmentTable
{
    public const string Sql = "INSERT INTO genesis.commitment (id) VALUES ($1)";

    public Commitment? Row { get; set; }
}
