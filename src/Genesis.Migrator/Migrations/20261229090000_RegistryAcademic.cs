using Genesis.Migrator.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Genesis.Migrator.Migrations;

/// <summary>
/// Adds <c>genesis.offering_component.parity</c> (the parity a secretariat fixes for biweekly series) and
/// <c>genesis.time_grid.session_minutes</c> (the length of one teaching session on a grid). Runs the files of
/// <c>Migrations/Sql/RegistryAcademic</c> listed in <see cref="MigrationSqlFiles.RegistryAcademic"/>, in that order.
/// The rules of <see cref="InitialSchema"/> apply.
/// </summary>
[DbContext(typeof(MigrationsDbContext))]
[Migration("20261229090000_RegistryAcademic")]
public sealed class RegistryAcademic : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        foreach (var (_, text) in EmbeddedSql.Files(MigrationSqlFiles.RegistryAcademicPrefix))
        {
            migrationBuilder.Sql(text);
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Migrations are forward-only.");
}
