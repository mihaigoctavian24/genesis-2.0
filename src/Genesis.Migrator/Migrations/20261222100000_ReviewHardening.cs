using Genesis.Migrator.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Genesis.Migrator.Migrations;

/// <summary>
/// Hardens the database-side guards after the phase 2 review: the two-key semester lock and its exclusive-mode check,
/// source consistency of commitments, override and leaf-group invariants that also hold when the other side changes,
/// the archived-semester guard on both row versions, the retention exemption bound to the migrator role, and the
/// audit-log insert policy of the API. Runs the files of <c>Migrations/Sql/ReviewHardening</c> listed in
/// <see cref="MigrationSqlFiles.ReviewHardening"/>, in that order. The rules of <see cref="InitialSchema"/> apply.
/// </summary>
[DbContext(typeof(MigrationsDbContext))]
[Migration("20261222100000_ReviewHardening")]
public sealed class ReviewHardening : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        foreach (var (_, text) in EmbeddedSql.Files(MigrationSqlFiles.ReviewHardeningPrefix))
        {
            migrationBuilder.Sql(text);
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Migrations are forward-only.");
}
