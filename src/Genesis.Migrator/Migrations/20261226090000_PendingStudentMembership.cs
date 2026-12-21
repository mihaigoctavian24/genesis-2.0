using Genesis.Migrator.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Genesis.Migrator.Migrations;

/// <summary>
/// Adds <c>genesis.pending_student_membership</c> (ADR-0017 §4): the group a student is meant to join, recorded by
/// e-mail before the student has an account, and consumed when the account is created. Runs the files of
/// <c>Migrations/Sql/PendingStudentMembership</c> listed in <see cref="MigrationSqlFiles.PendingStudentMembership"/>,
/// in that order. The rules of <see cref="InitialSchema"/> apply.
/// </summary>
[DbContext(typeof(MigrationsDbContext))]
[Migration("20261226090000_PendingStudentMembership")]
public sealed class PendingStudentMembership : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        foreach (var (_, text) in EmbeddedSql.Files(MigrationSqlFiles.PendingStudentMembershipPrefix))
        {
            migrationBuilder.Sql(text);
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Migrations are forward-only.");
}
