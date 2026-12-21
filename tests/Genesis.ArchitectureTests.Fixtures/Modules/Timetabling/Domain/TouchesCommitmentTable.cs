using Genesis.ArchitectureTests.Fixtures.Modules.Bookings.Domain;

namespace Genesis.ArchitectureTests.Fixtures.Modules.Timetabling.Domain;

/// <summary>Planted violation: a module other than Bookings that names the commitment table, maps it, reads its view and uses its entity.</summary>
public class TouchesCommitmentTable
{
    public const string Sql = "INSERT INTO genesis.commitment (id) VALUES ($1)";

    public const string ViewSql = "SELECT id FROM genesis.room_booking";

    public Commitment? Row { get; set; }

    public static string Map() => ToTable("commitment", "genesis");

    private static string ToTable(string name, string schema) => schema + "." + name;
}
