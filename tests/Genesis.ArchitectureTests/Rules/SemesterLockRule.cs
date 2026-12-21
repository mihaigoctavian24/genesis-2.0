using System.Text.RegularExpressions;

namespace Genesis.ArchitectureTests.Rules;

/// <summary>
/// The semester lock statement is written in one place, <c>Infrastructure/Persistence</c> (ADR-0014): every other source
/// takes the lock through <c>SemesterLock</c>, so a second spelling of the key cannot drift from the ledger's. The scan
/// is per line and matches every advisory-lock function, whatever the arguments: the transaction-level lock, the
/// session-level <c>pg_advisory_lock</c> (it outlives the transaction and stays on the pooled connection), the
/// <c>pg_try_</c> forms and the <c>_shared</c> forms. It matches from <c>advisory_</c> on, so a literal split after
/// <c>pg_</c> is still seen. Inside <c>Infrastructure/Persistence</c> only the exclusive transaction-level
/// <c>pg_advisory_xact_lock</c> is allowed.
/// </summary>
internal static partial class SemesterLockRule
{
    private const string ExemptDirectory = "Infrastructure/Persistence/";

    /// <summary>
    /// Lines of the <c>.cs</c> files under <paramref name="directory"/> that name an advisory-lock function, as
    /// <c>path:line</c>; in <c>Infrastructure/Persistence</c>, only the lines that name a form other than the exclusive
    /// transaction-level lock.
    /// </summary>
    public static IReadOnlyList<string> CheckSql(string directory)
    {
        var hits = new List<string>();
        if (!Directory.Exists(directory))
        {
            return hits;
        }

        foreach (var file in Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var relative = Path.GetRelativePath(directory, file).Replace('\\', '/');
            if (relative.StartsWith("obj/", StringComparison.Ordinal) || relative.StartsWith("bin/", StringComparison.Ordinal)
                || relative.Contains("/obj/", StringComparison.Ordinal) || relative.Contains("/bin/", StringComparison.Ordinal))
            {
                continue;
            }

            var exempt = relative.StartsWith(ExemptDirectory, StringComparison.Ordinal);
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                foreach (Match match in AdvisoryLock().Matches(lines[i]))
                {
                    if (!exempt || !IsExclusiveTransactionLock(lines[i], match))
                    {
                        hits.Add($"{relative}:{i + 1}");
                        break;
                    }
                }
            }
        }

        return hits;
    }

    // pg_advisory_xact_lock itself: the "pg_" prefix right before the match, and neither a "try_" form nor a "_shared" suffix.
    private static bool IsExclusiveTransactionLock(string line, Match match) =>
        match.Groups["try"].Length == 0
        && match.Groups["xact"].Length > 0
        && match.Groups["shared"].Length == 0
        && match.Index >= 3
        && line.AsSpan(match.Index - 3, 3).Equals("pg_", StringComparison.OrdinalIgnoreCase);

    // Every advisory-lock function name, from "advisory_" on (pg_advisory_lock, pg_advisory_xact_lock, pg_try_advisory_lock,
    // pg_try_advisory_xact_lock and the _shared forms); "try_" is captured when it precedes "advisory_".
    [GeneratedRegex(@"(?<try>try_)?advisory_(?<xact>xact_)?lock(?<shared>_shared)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AdvisoryLock();
}
