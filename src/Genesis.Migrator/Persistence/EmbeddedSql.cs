using System.Reflection;

namespace Genesis.Migrator.Persistence;

/// <summary>Reads SQL files embedded in the migrator assembly.</summary>
public static class EmbeddedSql
{
    private static readonly Assembly Source = typeof(EmbeddedSql).Assembly;

    /// <summary>Embedded SQL texts whose resource name starts with <paramref name="prefix"/>, ordered by ordinal resource name.</summary>
    public static IReadOnlyList<(string Name, string Text)> Files(string prefix)
    {
        ArgumentException.ThrowIfNullOrEmpty(prefix);
        return [.. Source.GetManifestResourceNames()
            .Where(n => n.StartsWith(prefix, StringComparison.Ordinal) && n.EndsWith(".sql", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .Select(n => (n, Read(n)))];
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
