using Genesis.Migrator.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Genesis.Migrator.Migrations;

/// <summary>
/// Hardens the Spaces registry after the phase 5 review: a room is a part of at most one divisible room (a unique index on
/// <c>room_composition.part_room_id</c>), and the published-use guard of a room also counts its future event bookings and reads
/// "today" in the institution's time zone. Runs the files of <c>Migrations/Sql/SpacesReviewFixes</c> listed in
/// <see cref="MigrationSqlFiles.SpacesReviewFixes"/>, in that order. The rules of <see cref="InitialSchema"/> apply.
/// </summary>
[DbContext(typeof(MigrationsDbContext))]
[Migration("20261231190000_SpacesReviewFixes")]
public sealed class SpacesReviewFixes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        foreach (var (_, text) in EmbeddedSql.Files(MigrationSqlFiles.SpacesReviewFixesPrefix))
        {
            migrationBuilder.Sql(text);
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Migrations are forward-only.");
}
