using System.Reflection;
using System.Text.RegularExpressions;
using NetArchTest.Rules;

namespace Genesis.ArchitectureTests.Rules;

/// <summary>
/// Only module Bookings touches the commitment registry (ADR-0005, D-22): no type outside it references the entity or its
/// context, and no source file outside it names the table in SQL.
/// </summary>
internal static partial class CommitmentOwnershipRule
{
    private const string BookingsNamespacePattern = @"^Genesis\.Api\.Modules\.Bookings(\.|$)";

    /// <summary>Types outside the Bookings namespace that depend on one of <paramref name="forbiddenTypes"/> (full names).</summary>
    public static IReadOnlyList<string> CheckTypes(Assembly assembly, string bookingsNamespacePattern, params string[] forbiddenTypes)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        var result = Types.InAssembly(assembly)
            .That().DoNotResideInNamespaceMatching(bookingsNamespacePattern)
            .Should().NotHaveDependencyOnAny(forbiddenTypes)
            .GetResult();
        return [.. (result.FailingTypes ?? []).Select(t => t.FullName ?? t.Name).Order(StringComparer.Ordinal)];
    }

    public static IReadOnlyList<string> CheckTypes(Assembly assembly) =>
        CheckTypes(
            assembly,
            BookingsNamespacePattern,
            "Genesis.Api.Modules.Bookings.Domain.Commitment",
            "Genesis.Api.Modules.Bookings.Persistence.CommitmentDbContext");

    /// <summary>
    /// Lines of the <c>.cs</c> files under <paramref name="directory"/> that read or write the commitment table, as
    /// <c>path:line</c>. Files in a <c>Modules/Bookings</c> folder, and build output, are not scanned.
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
            var path = file.Replace('\\', '/');
            if (path.Contains("/obj/", StringComparison.Ordinal) || path.Contains("/bin/", StringComparison.Ordinal)
                || path.Contains("/Modules/Bookings/", StringComparison.Ordinal))
            {
                continue;
            }

            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (SqlVerb().IsMatch(lines[i]) || SchemaQualified().IsMatch(lines[i]))
                {
                    hits.Add($"{Path.GetRelativePath(directory, file)}:{i + 1}");
                }
            }
        }

        return hits;
    }

    [GeneratedRegex(@"\b(from|into|update|join|table)\s+(genesis\.)?commitment\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SqlVerb();

    [GeneratedRegex(@"genesis\.commitment\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SchemaQualified();
}
