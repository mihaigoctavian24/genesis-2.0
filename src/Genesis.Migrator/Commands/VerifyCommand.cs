using System.Globalization;
using System.Text.RegularExpressions;
using Genesis.Migrator.Persistence;
using Npgsql;

namespace Genesis.Migrator.Commands;

/// <summary>
/// Runs the security invariants of <c>Verify/SecurityInventory.sql</c>: every block returns the rows that violate one
/// invariant. Prints the violations and returns 1 when there are any.
/// </summary>
internal static partial class VerifyCommand
{
    private const string InventoryResource = "Genesis.Migrator.Verify.SecurityInventory.sql";

    public static async Task<int> RunAsync(string connectionString, TextWriter output, CancellationToken ct)
    {
        var invariants = Parse(EmbeddedSql.Read(InventoryResource));
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);

        var failed = 0;
        foreach (var (name, sql) in invariants)
        {
            var rows = await ViolationsAsync(connection, sql, ct);
            if (rows.Count == 0)
            {
                output.WriteLine($"ok   {name}");
                continue;
            }

            failed++;
            output.WriteLine($"FAIL {name}");
            foreach (var row in rows)
            {
                output.WriteLine($"       {row}");
            }
        }

        output.WriteLine(failed == 0
            ? $"verify passed: {invariants.Count} invariants hold."
            : $"verify failed: {failed} of {invariants.Count} invariants violated.");
        return failed == 0 ? 0 : 1;
    }

    /// <summary>The named queries of an inventory file; a block starts with <c>-- invariant: name</c>.</summary>
    internal static IReadOnlyList<(string Name, string Sql)> Parse(string text)
    {
        var markers = Marker().Matches(text);
        var result = new List<(string, string)>();
        for (var i = 0; i < markers.Count; i++)
        {
            var start = markers[i].Index + markers[i].Length;
            var end = i + 1 < markers.Count ? markers[i + 1].Index : text.Length;
            result.Add((markers[i].Groups[1].Value, text[start..end].Trim()));
        }

        return result;
    }

    private static async Task<List<string>> ViolationsAsync(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<string>();
        while (await reader.ReadAsync(ct))
        {
            var cells = new string[reader.FieldCount];
            for (var i = 0; i < cells.Length; i++)
            {
                cells[i] = await reader.IsDBNullAsync(i, ct)
                    ? "NULL"
                    : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture) ?? string.Empty;
            }

            rows.Add(string.Join(" | ", cells));
        }

        return rows;
    }

    [GeneratedRegex(@"^-- invariant: (\w+)[ \t]*\r?\n", RegexOptions.Multiline)]
    private static partial Regex Marker();
}
