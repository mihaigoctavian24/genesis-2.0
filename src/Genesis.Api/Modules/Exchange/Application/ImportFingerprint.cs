using System.Security.Cryptography;
using System.Text.Json;

namespace Genesis.Api.Modules.Exchange.Application;

/// <summary>
/// A digest of what an import does to the registry: one JSON array per row, in row order, <c>[row, signature]</c> for a row whose
/// outcome depends on a choice made at the commit, otherwise <c>[row, class, key, details]</c> where the details are the sorted
/// <c>[column, code]</c> pairs of an error row or the <c>[column, old, new]</c> triples of a change. JSON escapes every value, so no
/// text in a cell or in the registry can make two different change sets read the same. The preview stores the digest and the commit
/// recomputes it inside its transaction; a different digest means the data changed in between, so the commit stops before writing
/// anything.
/// </summary>
internal static class ImportFingerprint
{
    public static string Compute(IEnumerable<(int Row, string Key, RowOutcome Outcome)> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartArray();
            foreach (var (row, key, outcome) in rows.OrderBy(r => r.Row))
            {
                writer.WriteStartArray();
                writer.WriteNumberValue(row);
                if (outcome.Signature is { } signature)
                {
                    writer.WriteStringValue("signature");
                    writer.WriteStringValue(signature);
                    writer.WriteStringValue(key);
                    writer.WriteEndArray();
                    continue;
                }

                writer.WriteStringValue(outcome.Class.ToString().ToLowerInvariant());
                writer.WriteStringValue(key);
                writer.WriteStartArray();
                if (outcome.Class == RowClass.Error)
                {
                    foreach (var (column, code) in outcome.Issues
                                 .Where(i => i.Severity == Readers.ImportSeverity.Error)
                                 .Select(i => (Column: i.Column ?? string.Empty, i.Code))
                                 .OrderBy(i => i.Column, StringComparer.Ordinal)
                                 .ThenBy(i => i.Code, StringComparer.Ordinal))
                    {
                        writer.WriteStartArray();
                        writer.WriteStringValue(column);
                        writer.WriteStringValue(code);
                        writer.WriteEndArray();
                    }
                }
                else
                {
                    foreach (var change in outcome.Changes.OrderBy(c => c.Column, StringComparer.Ordinal))
                    {
                        writer.WriteStartArray();
                        writer.WriteStringValue(change.Column);
                        writer.WriteStringValue(change.Old);
                        writer.WriteStringValue(change.New);
                        writer.WriteEndArray();
                    }
                }

                writer.WriteEndArray();
                writer.WriteEndArray();
            }

            writer.WriteEndArray();
        }

        hash.AppendData(buffer.GetBuffer(), 0, (int)buffer.Length);
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}
