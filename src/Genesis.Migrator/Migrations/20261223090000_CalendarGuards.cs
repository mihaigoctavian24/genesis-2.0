using Genesis.Migrator.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Genesis.Migrator.Migrations;

/// <summary>
/// Adds the two read-only checks the calendar module needs without reading other modules' tables: whether a semester
/// has a published or superseded timetable version (the structural lock, D-26) and whether a delivery period is used
/// by a course offering (the in-use check on shrink and delete, D-21). Both functions are <c>SECURITY INVOKER</c> and
/// executable by the API role only. Runs the files of <c>Migrations/Sql/CalendarGuards</c> listed in
/// <see cref="MigrationSqlFiles.CalendarGuards"/>, in that order. The rules of <see cref="InitialSchema"/> apply.
/// </summary>
[DbContext(typeof(MigrationsDbContext))]
[Migration("20261223090000_CalendarGuards")]
public sealed class CalendarGuards : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        foreach (var (_, text) in EmbeddedSql.Files(MigrationSqlFiles.CalendarGuardsPrefix))
        {
            migrationBuilder.Sql(text);
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Migrations are forward-only.");
}
