using System.Reflection;
using System.Text.RegularExpressions;

namespace Genesis.ArchitectureTests.Rules;

/// <summary>
/// The audit trail is built from SaveChanges change tracking (D-16, N-05), so the source never writes an audited table
/// another way: no SQL text that inserts into, updates, deletes from or truncates one, and no
/// <c>ExecuteUpdate</c>/<c>ExecuteDelete</c> on an audited entity set. A runtime guard refuses the EF paths as well;
/// raw Npgsql commands are visible only here.
/// </summary>
internal static partial class AuditedWriteRule
{
    private const string AuditedAttributeName = "AuditedAttribute";

    /// <summary>The tables of the entities marked <c>[Audited]</c> in <paramref name="assembly"/> (the attribute's category).</summary>
    public static IReadOnlyList<string> AuditedTables(Assembly assembly) =>
        [.. AuditedEntities(assembly).Select(entry => entry.Table).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>
    /// The names under which code reaches an audited entity set: the <c>DbSet</c> properties of every context, and
    /// <c>Set&lt;Entity&gt;</c>.
    /// </summary>
    public static IReadOnlyList<string> AuditedSets(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        var audited = AuditedEntities(assembly).Select(entry => entry.Type).ToHashSet();
        var names = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var type in audited)
        {
            names.Add($"Set<{type.Name}>");
        }

        foreach (var context in LoadableTypes(assembly).Where(IsDbContext))
        {
            foreach (var property in context.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (property.PropertyType is { IsGenericType: true } set
                    && set.GetGenericTypeDefinition().FullName == "Microsoft.EntityFrameworkCore.DbSet`1"
                    && audited.Contains(set.GetGenericArguments()[0]))
                {
                    names.Add(property.Name);
                }
            }
        }

        return [.. names];
    }

    /// <summary>Lines of the <c>.cs</c> files under <paramref name="directory"/> whose SQL writes one of <paramref name="tables"/>, as <c>path:line</c>.</summary>
    public static IReadOnlyList<string> CheckSql(string directory, IReadOnlyCollection<string> tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        var hits = new List<string>();
        foreach (var (file, lines) in Sources(directory))
        {
            for (var i = 0; i < lines.Length; i++)
            {
                foreach (Match match in SqlWrite().Matches(lines[i]))
                {
                    if (tables.Contains(match.Groups["table"].Value, StringComparer.OrdinalIgnoreCase))
                    {
                        hits.Add($"{Path.GetRelativePath(directory, file)}:{i + 1}");
                        break;
                    }
                }
            }
        }

        return hits;
    }

    /// <summary>
    /// Statements of the <c>.cs</c> files under <paramref name="directory"/> that call <c>ExecuteUpdate</c> or
    /// <c>ExecuteDelete</c> on one of <paramref name="sets"/>, as <c>path:line</c> of the call.
    /// </summary>
    public static IReadOnlyList<string> CheckBulk(string directory, IReadOnlyCollection<string> sets)
    {
        ArgumentNullException.ThrowIfNull(sets);
        var hits = new List<string>();
        foreach (var (file, lines) in Sources(directory))
        {
            // A statement may span lines; it ends at a semicolon.
            var statementStart = 0;
            var statement = new System.Text.StringBuilder();
            for (var i = 0; i < lines.Length; i++)
            {
                statement.Append(lines[i]).Append('\n');
                if (!lines[i].Contains(';', StringComparison.Ordinal) && i < lines.Length - 1)
                {
                    continue;
                }

                var text = statement.ToString();
                if (BulkCall().Match(text) is { Success: true } call && sets.Any(set => NamesSet(text, set)))
                {
                    var line = statementStart + text[..call.Index].Count(c => c == '\n');
                    hits.Add($"{Path.GetRelativePath(directory, file)}:{line + 1}");
                }

                statement.Clear();
                statementStart = i + 1;
            }
        }

        return hits;
    }

    private static bool NamesSet(string statement, string set) =>
        set.StartsWith("Set<", StringComparison.Ordinal)
            ? statement.Contains(set, StringComparison.Ordinal)
            : Regex.IsMatch(statement, @"\b" + Regex.Escape(set) + @"\b", RegexOptions.CultureInvariant);

    private static IEnumerable<(string File, string[] Lines)> Sources(string directory)
    {
        if (!Directory.Exists(directory))
        {
            yield break;
        }

        foreach (var file in Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var path = file.Replace('\\', '/');
            if (path.Contains("/obj/", StringComparison.Ordinal) || path.Contains("/bin/", StringComparison.Ordinal))
            {
                continue;
            }

            yield return (file, File.ReadAllLines(file));
        }
    }

    private static IEnumerable<(Type Type, string Table)> AuditedEntities(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        foreach (var type in LoadableTypes(assembly))
        {
            var attribute = type.GetCustomAttributes(inherit: false).FirstOrDefault(a => a.GetType().Name == AuditedAttributeName);
            if (attribute?.GetType().GetProperty("Category")?.GetValue(attribute) is string table)
            {
                yield return (type, table);
            }
        }
    }

    private static bool IsDbContext(Type type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current.FullName == "Microsoft.EntityFrameworkCore.DbContext")
            {
                return true;
            }
        }

        return false;
    }

    private static Type[] LoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return [.. exception.Types.OfType<Type>()];
        }
    }

    [GeneratedRegex(
        @"\b(?:insert\s+into|update|delete\s+from|merge\s+into|truncate(?:\s+table)?)\s+(?:only\s+)?(?:""?genesis""?\s*\.\s*)?""?(?<table>[a-z_][a-z0-9_]*)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SqlWrite();

    [GeneratedRegex(@"\bExecute(?:Update|Delete)(?:Async)?\s*\(", RegexOptions.CultureInvariant)]
    private static partial Regex BulkCall();
}
