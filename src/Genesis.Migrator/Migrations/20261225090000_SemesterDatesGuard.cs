using Genesis.Migrator.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Genesis.Migrator.Migrations;

/// <summary>
/// Guards the dates of the semesters (SRS-CAL-02): two semesters of the same academic year cannot overlap (exclusion
/// constraint <c>semester_no_overlap</c>), and a semester lies inside its academic year, checked from the semester and
/// from the year (triggers <c>semester_within_year</c> and <c>academic_year_semesters_within</c>). Runs the files of
/// <c>Migrations/Sql/SemesterDatesGuard</c> listed in <see cref="MigrationSqlFiles.SemesterDatesGuard"/>, in that order.
/// The rules of <see cref="InitialSchema"/> apply.
/// </summary>
[DbContext(typeof(MigrationsDbContext))]
[Migration("20261225090000_SemesterDatesGuard")]
public sealed class SemesterDatesGuard : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        foreach (var (_, text) in EmbeddedSql.Files(MigrationSqlFiles.SemesterDatesGuardPrefix))
        {
            migrationBuilder.Sql(text);
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Migrations are forward-only.");
}
