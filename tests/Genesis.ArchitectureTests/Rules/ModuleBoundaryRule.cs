using System.Reflection;
using NetArchTest.Rules;

namespace Genesis.ArchitectureTests.Rules;

/// <summary>Module boundary rule: only Public namespaces of other modules, only downwards or along allowed edges.</summary>
internal static class ModuleBoundaryRule
{
    public static IReadOnlyList<string> Check(Assembly assembly, string modulesRoot)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        var prefix = modulesRoot + ".";
        var namespaces = assembly.GetTypes()
            .Select(t => t.Namespace)
            .OfType<string>()
            .Where(ns => ns.StartsWith(prefix, StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

        var violations = new List<string>();
        foreach (var ns in namespaces.Where(ns => !ModuleLevels.IsKnown(ModuleOf(ns, prefix))))
        {
            violations.Add($"{ns} : unknown module '{ModuleOf(ns, prefix)}'");
        }

        // Dependencies are matched against the exact top-level types of each namespace, not the namespace string:
        // NetArchTest matches namespaces by prefix, so "...Spaces" would also catch every use of "...Spaces.Public".
        var typesByNamespace = assembly.GetTypes()
            .Where(t => !t.IsNested && t.Namespace is not null && t.FullName is not null)
            .GroupBy(t => t.Namespace!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(t => t.FullName!).ToArray(), StringComparer.Ordinal);

        foreach (var target in namespaces)
        {
            var to = ModuleOf(target, prefix);
            if (!typesByNamespace.TryGetValue(target, out var targetTypes) || targetTypes.Length == 0)
            {
                continue;
            }

            var result = Types.InAssembly(assembly)
                .Should().NotHaveDependencyOnAny(targetTypes)
                .GetResult();
            if (result.IsSuccessful)
            {
                continue;
            }

            foreach (var type in result.FailingTypes ?? [])
            {
                var typeNamespace = NamespaceOf(type.FullName);
                if (typeNamespace is null || !typeNamespace.StartsWith(prefix, StringComparison.Ordinal))
                {
                    continue;
                }

                var from = ModuleOf(typeNamespace, prefix);
                if (from == to)
                {
                    continue;
                }

                var edge = $"{type.FullName} -> {target}";
                if (!ModuleLevels.IsKnown(from) || !ModuleLevels.IsKnown(to))
                {
                    violations.Add($"{edge} : unknown module");
                    continue;
                }

                if (!ModuleLevels.IsPublic(modulesRoot, to, target))
                {
                    violations.Add($"{edge} : non-Public namespace of {to}");
                }

                if (!ModuleLevels.MayCall(from, to))
                {
                    violations.Add($"{edge} : {from} (level {ModuleLevels.Levels[from]}) may not call {to} (level {ModuleLevels.Levels[to]})");
                }
            }
        }

        return violations;
    }

    private static string? NamespaceOf(string? fullName)
    {
        var outer = fullName?.Split('/')[0];
        var dot = outer?.LastIndexOf('.') ?? -1;
        return dot > 0 ? outer![..dot] : null;
    }

    private static string ModuleOf(string ns, string prefix) =>
        ns[prefix.Length..].Split('.')[0];
}
