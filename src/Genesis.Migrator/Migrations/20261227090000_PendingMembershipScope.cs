using Genesis.Migrator.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Genesis.Migrator.Migrations;

/// <summary>
/// Scopes <c>genesis.pending_student_membership</c> to the faculty of the group (phase 4 review): the blanket
/// <c>api_all</c> policy gives way to read, insert and delete policies on the group's faculty, like <c>placement</c>, and
/// the API loses the UPDATE grant it never used. Runs the files of <c>Migrations/Sql/PendingMembershipScope</c> listed
/// in <see cref="MigrationSqlFiles.PendingMembershipScope"/>, in that order. The rules of <see cref="InitialSchema"/> apply.
/// </summary>
[DbContext(typeof(MigrationsDbContext))]
[Migration("20261227090000_PendingMembershipScope")]
public sealed class PendingMembershipScope : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        foreach (var (_, text) in EmbeddedSql.Files(MigrationSqlFiles.PendingMembershipScopePrefix))
        {
            migrationBuilder.Sql(text);
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Migrations are forward-only.");
}
