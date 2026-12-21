using System.Reflection;
using NetArchTest.Rules;

namespace Genesis.ArchitectureTests.Rules;

/// <summary>
/// An assembly must not depend on infrastructure namespaces nor on Genesis namespaces
/// outside its allowed set. Used for the pure core libraries and for host-to-host isolation.
/// </summary>
internal static class InfrastructureFreeRule
{
    public static readonly string[] InfrastructurePrefixes =
    [
        "Microsoft.EntityFrameworkCore",
        "Microsoft.AspNetCore",
        "Npgsql",
        "Hangfire",
        "StackExchange.Redis",
        "Serilog",
    ];

    public static readonly string[] GenesisAssemblies =
    [
        "Genesis.Scheduling",
        "Genesis.Engine",
        "Genesis.Contracts",
        "Genesis.ServiceDefaults",
        "Genesis.Api",
        "Genesis.Worker",
        "Genesis.AppHost",
        "Genesis.Migrator",
    ];

    /// <summary>Types of <paramref name="assembly"/> that depend on infrastructure or on a Genesis namespace not in <paramref name="allowedGenesis"/>.</summary>
    public static IReadOnlyList<string> Check(Assembly assembly, params string[] allowedGenesis) =>
        Check(assembly, banInfrastructure: true, allowedGenesis);

    public static IReadOnlyList<string> Check(Assembly assembly, bool banInfrastructure, params string[] allowedGenesis)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        var forbidden = new List<string>();
        if (banInfrastructure)
        {
            forbidden.AddRange(InfrastructurePrefixes);
        }

        forbidden.AddRange(GenesisAssemblies.Where(g => !allowedGenesis.Contains(g, StringComparer.Ordinal)));
        if (forbidden.Count == 0)
        {
            return [];
        }

        var result = Types.InAssembly(assembly)
            .ShouldNot()
            .HaveDependencyOnAny([.. forbidden])
            .GetResult();
        var failing = result.IsSuccessful ? [] : (result.FailingTypes ?? []).Select(t => t.FullName ?? t.Name);

        // Namespaces alone miss assemblies whose types live in someone else's namespace (Genesis.ServiceDefaults
        // declares Microsoft.Extensions.Hosting), so the assembly references are checked by name as well.
        var references = assembly.GetReferencedAssemblies()
            .Select(r => r.Name)
            .OfType<string>()
            .Where(name => forbidden.Any(f => name == f || name.StartsWith(f + ".", StringComparison.Ordinal)))
            .Select(name => $"assembly reference {name}");

        return [.. failing, .. references];
    }
}
