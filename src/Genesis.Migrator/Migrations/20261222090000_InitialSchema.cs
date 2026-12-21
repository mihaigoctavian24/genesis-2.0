using Genesis.Migrator.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Genesis.Migrator.Migrations;

/// <summary>
/// Creates the application schema by running every embedded file of <c>Migrations/Sql/Initial</c> in ordinal name order.
/// Rules for all migrations: a migration published on main is immutable and later changes are new migrations;
/// <c>CREATE INDEX CONCURRENTLY</c> goes alone in its own <c>migrationBuilder.Sql(..., suppressTransaction: true)</c>;
/// constraints on existing data are added <c>NOT VALID</c> and then validated. Migrations are forward-only.
/// </summary>
[DbContext(typeof(MigrationsDbContext))]
[Migration("20261222090000_InitialSchema")]
public sealed class InitialSchema : Migration
{
    private const string Prefix = "Genesis.Migrator.Migrations.Sql.Initial.";

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        foreach (var (_, text) in EmbeddedSql.Files(Prefix))
        {
            migrationBuilder.Sql(text);
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Migrations are forward-only.");
}
