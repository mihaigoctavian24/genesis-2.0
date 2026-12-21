using System.Runtime.CompilerServices;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Migrator.Persistence;
using Npgsql;

namespace Genesis.Database.Tests.Security;

/// <summary>
/// The security surface of the database as a sorted text file under version control, reviewed like the API contract:
/// any change to roles, ACLs, RLS, policies, functions or triggers shows in the pull request diff. The same file must
/// hold on every supported PostgreSQL major. Set <c>GENESIS_UPDATE_SNAPSHOT=1</c> to rewrite it.
/// </summary>
public sealed class SecuritySurfaceSnapshotTests(PostgresFixture fixture)
{
    private const string SnapshotFile = "security-surface.txt";

    [Fact]
    public async Task The_security_surface_matches_the_committed_snapshot()
    {
        await using var database = await fixture.CloneAsync(nameof(SecuritySurfaceSnapshotTests));
        var actual = await ReadSurfaceAsync(database);

        if (Environment.GetEnvironmentVariable("GENESIS_UPDATE_SNAPSHOT") == "1")
        {
            await File.WriteAllTextAsync(SourcePath(), actual, TestContext.Current.CancellationToken);
            return;
        }

        var expected = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Snapshots", SnapshotFile), TestContext.Current.CancellationToken);
        actual.Should().Be(expected, because: "the security surface changed; review the diff and regenerate with GENESIS_UPDATE_SNAPSHOT=1:\n" + Diff(expected, actual));
    }

    [Fact]
    public async Task The_listing_is_sorted_and_has_no_definition_text()
    {
        await using var database = await fixture.CloneAsync(nameof(The_listing_is_sorted_and_has_no_definition_text));
        var lines = (await ReadSurfaceAsync(database)).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        lines.Should().BeInAscendingOrder(StringComparer.Ordinal);
        lines.Should().OnlyHaveUniqueItems();
    }

    private static async Task<string> ReadSurfaceAsync(TestDatabase database)
    {
        await using var connection = await database.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand(EmbeddedSql.Read("Genesis.Migrator.Verify.SecuritySurface.sql"), connection);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var text = new System.Text.StringBuilder();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            text.Append(reader.GetString(0)).Append('\n');
        }

        return text.ToString();
    }

    private static string Diff(string expected, string actual)
    {
        var before = expected.Split('\n', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        var after = actual.Split('\n', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        var lines = before.Except(after).Order(StringComparer.Ordinal).Select(l => "- " + l)
            .Concat(after.Except(before).Order(StringComparer.Ordinal).Select(l => "+ " + l));
        return string.Join('\n', lines);
    }

    private static string SourcePath([CallerFilePath] string caller = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(caller)!, "..", "Snapshots", SnapshotFile), "/");
}
