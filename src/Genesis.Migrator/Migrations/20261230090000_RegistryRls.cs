using Genesis.Migrator.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Genesis.Migrator.Migrations;

/// <summary>
/// Replaces the blanket <c>api_all</c> policy of <c>program</c>, <c>student_group</c>, <c>course</c>, <c>course_offering</c> and
/// <c>offering_audience</c> with open reads and writes limited to the faculties of the request's context, as the faculty-owned
/// data already is elsewhere. Runs the files of <c>Migrations/Sql/RegistryRls</c> listed in <see cref="MigrationSqlFiles.RegistryRls"/>,
/// in that order. The rules of <see cref="InitialSchema"/> apply.
/// </summary>
[DbContext(typeof(MigrationsDbContext))]
[Migration("20261230090000_RegistryRls")]
public sealed class RegistryRls : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        foreach (var (_, text) in EmbeddedSql.Files(MigrationSqlFiles.RegistryRlsPrefix))
        {
            migrationBuilder.Sql(text);
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Migrations are forward-only.");
}
