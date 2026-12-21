using System.Reflection;
using Genesis.Migrator.Migrations;

namespace Genesis.Migrator.Persistence;

/// <summary>Reads SQL files embedded in the migrator assembly.</summary>
public static class EmbeddedSql
{
    private static readonly Assembly Source = typeof(EmbeddedSql).Assembly;

    /// <summary>
    /// The embedded SQL texts of a migration, in the order of its closed list in <see cref="MigrationSqlFiles"/>.
    /// Throws when the prefix has no list, when the list names a file twice, or when the embedded files under the
    /// prefix differ from the list.
    /// </summary>
    public static IReadOnlyList<(string Name, string Text)> Files(string prefix)
    {
        ArgumentException.ThrowIfNullOrEmpty(prefix);
        if (!MigrationSqlFiles.ByPrefix.TryGetValue(prefix, out var listed))
        {
            throw new InvalidOperationException($"No closed SQL file list is declared for {prefix}.");
        }

        return Files(prefix, listed);
    }

    /// <summary>
    /// The embedded SQL texts under <paramref name="prefix"/>, in the order of <paramref name="listed"/>. Throws when the
    /// list names a file twice (it would run twice on fresh databases only) or when the embedded files differ from it.
    /// </summary>
    public static IReadOnlyList<(string Name, string Text)> Files(string prefix, IReadOnlyList<string> listed)
    {
        ArgumentException.ThrowIfNullOrEmpty(prefix);
        ArgumentNullException.ThrowIfNull(listed);
        var duplicates = listed
            .GroupBy(file => file, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .Order(StringComparer.Ordinal)
            .ToList();
        if (duplicates.Count > 0)
        {
            throw new InvalidOperationException(
                $"The closed SQL file list of {prefix} names files more than once: [{string.Join(", ", duplicates)}].");
        }

        var embedded = Names(prefix).ToHashSet(StringComparer.Ordinal);
        var expected = listed.Select(file => prefix + file).ToList();
        var unlisted = embedded.Except(expected, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var missing = expected.Except(embedded, StringComparer.Ordinal).ToList();
        if (unlisted.Count > 0 || missing.Count > 0)
        {
            throw new InvalidOperationException(
                $"The embedded SQL files under {prefix} differ from the closed list: unlisted [{string.Join(", ", unlisted)}], missing [{string.Join(", ", missing)}].");
        }

        return [.. expected.Select(n => (n, Read(n)))];
    }

    /// <summary>Names of the embedded <c>.sql</c> resources whose name starts with <paramref name="prefix"/>, in ordinal order.</summary>
    public static IReadOnlyList<string> Names(string prefix)
    {
        ArgumentException.ThrowIfNullOrEmpty(prefix);
        return [.. Source.GetManifestResourceNames()
            .Where(n => n.StartsWith(prefix, StringComparison.Ordinal) && n.EndsWith(".sql", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)];
    }

    /// <summary>Text of the embedded resource <paramref name="name"/>.</summary>
    public static string Read(string name)
    {
        using var stream = Source.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Embedded resource not found: {name}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
