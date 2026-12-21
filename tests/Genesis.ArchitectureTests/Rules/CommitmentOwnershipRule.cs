using System.Reflection;
using System.Text.RegularExpressions;
using NetArchTest.Rules;

namespace Genesis.ArchitectureTests.Rules;

/// <summary>
/// Only module Bookings touches the commitment registry (ADR-0005, D-22): no type outside it references the entity, its
/// context or the ledger's lock-holding unit of work, and no source file outside it names the table (or the
/// <c>room_booking</c> view over it) in SQL or in a mapping. The scan is per line: SQL split across string literals on
/// several lines is not seen, which the database's own guards (grants, the semester-lock trigger) back up.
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

    /// <summary>Types outside Bookings and the persistence infrastructure that can open a scope holding a semester lock.</summary>
    public static IReadOnlyList<string> CheckLedgerUnitOfWork(Assembly assembly) =>
        CheckTypes(
            assembly,
            @"^Genesis\.Api\.(Modules\.Bookings|Infrastructure\.Persistence)(\.|$)",
            "Genesis.Api.Infrastructure.Persistence.ILedgerUnitOfWork");

    /// <summary>
    /// Lines of the <c>.cs</c> files under <paramref name="directory"/> that read or write the commitment table, as
    /// <c>path:line</c>. The module folder <c>Modules/Bookings</c> directly under <paramref name="directory"/>, and build
    /// output, are not scanned.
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
                || relative.Contains("/obj/", StringComparison.Ordinal) || relative.Contains("/bin/", StringComparison.Ordinal)
                || relative.StartsWith("Modules/Bookings/", StringComparison.Ordinal))
            {
                continue;
            }

            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (SqlVerb().IsMatch(lines[i]) || SchemaQualified().IsMatch(lines[i]) || Mapping().IsMatch(lines[i]) || View().IsMatch(lines[i]))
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

    // An EF mapping of the table in another module's context: ToTable("commitment", ...).
    [GeneratedRegex(@"\bToTable\s*\(\s*""commitment""", RegexOptions.CultureInvariant)]
    private static partial Regex Mapping();

    // The room_booking view reads commitment.
    [GeneratedRegex(@"\broom_booking\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex View();
}
