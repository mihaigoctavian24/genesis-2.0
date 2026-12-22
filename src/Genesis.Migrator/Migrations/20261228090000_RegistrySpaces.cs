using Genesis.Migrator.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Genesis.Migrator.Migrations;

/// <summary>
/// Adds <c>genesis.room.events_only</c> (rooms used only for events) and the function
/// <c>genesis.room_has_published_occurrences</c> that guards a room against changes while a published timetable uses it.
/// Runs the files of
/// <c>Migrations/Sql/RegistrySpaces</c> listed in <see cref="MigrationSqlFiles.RegistrySpaces"/>,
/// in that order. The rules of <see cref="InitialSchema"/> apply.
/// </summary>
[DbContext(typeof(MigrationsDbContext))]
[Migration("20261228090000_RegistrySpaces")]
public sealed class RegistrySpaces : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        foreach (var (_, text) in EmbeddedSql.Files(MigrationSqlFiles.RegistrySpacesPrefix))
        {
            migrationBuilder.Sql(text);
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Migrations are forward-only.");
}
