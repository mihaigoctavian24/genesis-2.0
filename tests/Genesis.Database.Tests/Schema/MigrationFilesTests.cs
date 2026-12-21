using System.Security.Cryptography;
using System.Text;
using Genesis.Migrator.Migrations;
using Genesis.Migrator.Persistence;

namespace Genesis.Database.Tests.Schema;

/// <summary>
/// A published migration runs a closed, pinned set of SQL files (N-04): the embedded files under each migration's prefix
/// are exactly its declared list, and the SQL of <c>20261222090000_InitialSchema</c> is byte-identical to what was published.
/// </summary>
public sealed class MigrationFilesTests
{
    // SHA-256 over every file of the initial migration, in execution order, of "<file name>\n<file text>".
    // A change here means the published InitialSchema changed: revert it and write a new migration instead.
    private const string InitialSchemaSha256 = "479e93feb14f94c1d1ea6298f5209b8b94f9e12ba6d4463ee7230261763573a5";

    public static TheoryData<string> Prefixes() => [.. MigrationSqlFiles.ByPrefix.Keys];

    [Theory]
    [MemberData(nameof(Prefixes))]
    public void The_embedded_files_of_a_migration_are_exactly_its_closed_list_in_ordinal_order(string prefix)
    {
        var listed = MigrationSqlFiles.ByPrefix[prefix];
        listed.Should().BeInAscendingOrder(StringComparer.Ordinal);
        listed.Should().OnlyHaveUniqueItems();
        EmbeddedSql.Names(prefix).Should().Equal(listed.Select(file => prefix + file));
        EmbeddedSql.Files(prefix).Select(f => f.Name).Should().Equal(listed.Select(file => prefix + file));
    }

    [Fact]
    public void The_initial_schema_sql_is_unchanged_since_publication()
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var (name, text) in EmbeddedSql.Files(MigrationSqlFiles.InitialPrefix))
        {
            sha.AppendData(Encoding.UTF8.GetBytes(name[MigrationSqlFiles.InitialPrefix.Length..] + "\n" + text));
        }

        Convert.ToHexStringLower(sha.GetHashAndReset()).Should().Be(InitialSchemaSha256);
    }

    [Fact]
    public void A_closed_list_naming_a_file_twice_is_refused()
    {
        var prefix = MigrationSqlFiles.ReviewHardeningPrefix;
        IReadOnlyList<string> listed = [.. MigrationSqlFiles.ReviewHardening, MigrationSqlFiles.ReviewHardening[0]];

        var act = () => EmbeddedSql.Files(prefix, listed);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage($"*more than once*{MigrationSqlFiles.ReviewHardening[0]}*");
    }

    [Fact]
    public void A_prefix_without_a_closed_list_is_refused()
    {
        var act = () => EmbeddedSql.Files("Genesis.Migrator.Migrations.Sql.Unknown.");
        act.Should().Throw<InvalidOperationException>();
    }
}
