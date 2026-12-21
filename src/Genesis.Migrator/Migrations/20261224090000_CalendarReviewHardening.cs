using Genesis.Migrator.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Genesis.Migrator.Migrations;

/// <summary>
/// Hardens the calendar guards after the phase 3 review: a delivery period used by a course offering cannot lose weeks,
/// enforced on the period row so a concurrent offering writer and a week-mask change serialise instead of racing past
/// the read-only <c>delivery_period_in_use</c> check (D-21). Runs the files of <c>Migrations/Sql/CalendarReviewHardening</c>
/// listed in <see cref="MigrationSqlFiles.CalendarReviewHardening"/>, in that order. The rules of <see cref="InitialSchema"/> apply.
/// </summary>
[DbContext(typeof(MigrationsDbContext))]
[Migration("20261224090000_CalendarReviewHardening")]
public sealed class CalendarReviewHardening : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        foreach (var (_, text) in EmbeddedSql.Files(MigrationSqlFiles.CalendarReviewHardeningPrefix))
        {
            migrationBuilder.Sql(text);
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Migrations are forward-only.");
}
