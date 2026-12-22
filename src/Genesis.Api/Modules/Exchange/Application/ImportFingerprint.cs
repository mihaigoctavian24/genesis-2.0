using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Genesis.Api.Modules.Exchange.Application;

/// <summary>
/// A digest of what an import does to the registry: one canonical line per row (<c>row|class|key|column:old→new</c>), in row
/// order. The preview stores it and the commit recomputes it inside its transaction; a different digest means the data changed in
/// between, so the commit stops before writing anything.
/// </summary>
internal static class ImportFingerprint
{
    public static string Compute(IEnumerable<(int Row, string Key, RowOutcome Outcome)> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var builder = new StringBuilder();
        foreach (var (row, key, outcome) in rows.OrderBy(r => r.Row))
        {
            builder.Append(row.ToString(CultureInfo.InvariantCulture)).Append('|');
            if (outcome.Signature is { } signature)
            {
                builder.Append(signature).Append('|').Append(key).Append('\n');
                continue;
            }

            builder.Append(outcome.Class.ToString().ToLowerInvariant()).Append('|').Append(key).Append('|');
            if (outcome.Class == RowClass.Error)
            {
                builder.AppendJoin(',', outcome.Issues.Where(i => i.Severity == Readers.ImportSeverity.Error).Select(i => $"{i.Column}:{i.Code}").Order(StringComparer.Ordinal));
            }
            else
            {
                builder.AppendJoin(';', outcome.Changes.OrderBy(c => c.Column, StringComparer.Ordinal).Select(c => $"{c.Column}:{c.Old}→{c.New}"));
            }

            builder.Append('\n');
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
    }
}
