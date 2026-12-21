namespace Genesis.ArchitectureTests.Rules;

/// <summary>
/// The semester lock statement is written in one place, <c>Infrastructure/Persistence</c> (ADR-0014): every other source
/// takes the lock through <c>SemesterLock</c>, so a second spelling of the key cannot drift from the ledger's. The scan
/// is per line and looks for the function name, whatever the arguments.
/// </summary>
internal static class SemesterLockRule
{
    private const string LockFunction = "pg_advisory_xact_lock";

    /// <summary>Lines of the <c>.cs</c> files under <paramref name="directory"/> that name the lock function, as <c>path:line</c>.</summary>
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
                || relative.Contains("/obj/", StringComparison.Ordinal) || relative.Contains("/bin/", StringComparison.Ordinal)
                || relative.StartsWith("Infrastructure/Persistence/", StringComparison.Ordinal))
            {
                continue;
            }

            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (lines[i].Contains(LockFunction, StringComparison.OrdinalIgnoreCase))
                {
                    hits.Add($"{relative}:{i + 1}");
                }
            }
        }

        return hits;
    }
}
