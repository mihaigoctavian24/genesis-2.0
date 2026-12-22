using Genesis.Migrator.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Genesis.Migrator.Migrations;

/// <summary>
/// The database side of the phase 5 code review of the academic registry: placements that a change of a meeting series or of
/// an offering's delivery period would leave outside their weeks are refused, the tables an offering owns are written only in
/// the context of its initiating faculty, and each faculty makes only its own transitions of an audience agreement. Runs the files
/// of <c>Migrations/Sql/AcademicReviewFixes</c> listed in <see cref="MigrationSqlFiles.AcademicReviewFixes"/>, in that order.
/// The rules of <see cref="InitialSchema"/> apply.
/// </summary>
[DbContext(typeof(MigrationsDbContext))]
[Migration("20261231180000_AcademicReviewFixes")]
public sealed class AcademicReviewFixes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        foreach (var (_, text) in EmbeddedSql.Files(MigrationSqlFiles.AcademicReviewFixesPrefix))
        {
            migrationBuilder.Sql(text);
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Migrations are forward-only.");
}
