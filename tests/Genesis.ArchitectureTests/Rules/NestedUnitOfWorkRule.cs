using System.Reflection;
using System.Runtime.CompilerServices;

namespace Genesis.ArchitectureTests.Rules;

/// <summary>
/// Modules do not open nested units of work. A port whose methods receive an <c>IUnitOfWorkScope</c> promises to work
/// inside the caller's transaction (<c>IUserProvisioningParticipant</c>, the student-membership linker, the audit writer);
/// a type that implements such a port and also holds an <c>IUnitOfWork</c> or <c>ILedgerUnitOfWork</c> could open a second
/// transaction beside the caller's, with another snapshot and another RLS context, and commit or fail apart from it.
/// <para>
/// The scan is by type name, over constructor parameters and instance fields (including the fields a primary constructor
/// captures) of the type and of its base classes, looking through generic arguments such as <c>Func&lt;IUnitOfWork&gt;</c>.
/// A service locator (<c>IServiceProvider</c>, <c>IServiceScopeFactory</c>) counts too: it could resolve a unit of work
/// later. Types under a namespace prefix only. An exempt type must still be a violation, so an exemption that silences
/// nothing is reported instead of hiding the violation of a later change.
/// </para>
/// </summary>
internal static class NestedUnitOfWorkRule
{
    private const string ScopeType = "IUnitOfWorkScope";

    private static readonly HashSet<string> UnitOfWorkTypes = new(StringComparer.Ordinal)
    {
        "IUnitOfWork", "ILedgerUnitOfWork", "IServiceProvider", "IServiceScopeFactory",
    };

    /// <summary>
    /// The types under <paramref name="namespacePrefix"/> that implement a scope-taking port and depend on a unit of work,
    /// as <c>Type: depends on IUnitOfWork (port IPort)</c>, except the types named in <paramref name="exempt"/>.
    /// </summary>
    public static IReadOnlyList<string> Check(Assembly assembly, string namespacePrefix, IReadOnlySet<string> exempt)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentNullException.ThrowIfNull(exempt);

        var violations = new List<string>();
        var silenced = new HashSet<string>(StringComparer.Ordinal);
        foreach (var type in Implementers(assembly, namespacePrefix))
        {
            var dependencies = UnitOfWorkDependencies(type).ToList();
            if (exempt.Contains(type.Name))
            {
                if (dependencies.Count > 0)
                {
                    silenced.Add(type.Name);
                }

                continue;
            }

            foreach (var dependency in dependencies)
            {
                violations.Add($"{type.Name}: depends on {dependency} (port {string.Join(", ", ScopeTakingPorts(type).Select(p => p.Name))})");
            }
        }

        foreach (var name in exempt.Except(silenced))
        {
            violations.Add($"{name}: exempt, but it is not a scope-taking implementer that holds a unit of work; drop the exemption");
        }

        return [.. violations.Order(StringComparer.Ordinal)];
    }

    /// <summary>The types under <paramref name="namespacePrefix"/> that implement a scope-taking port, by name; for the rule's own premise check.</summary>
    public static IReadOnlyList<string> Implementers(Assembly assembly, string namespacePrefix, out int ports)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        var types = Implementers(assembly, namespacePrefix).ToList();
        ports = types.SelectMany(ScopeTakingPorts).Select(p => p.FullName).Distinct(StringComparer.Ordinal).Count();
        return [.. types.Select(t => t.Name).Order(StringComparer.Ordinal)];
    }

    private static IEnumerable<Type> Implementers(Assembly assembly, string namespacePrefix) =>
        assembly.GetTypes()
            .Where(t => t.Namespace is { } ns && (ns == namespacePrefix || ns.StartsWith(namespacePrefix + ".", StringComparison.Ordinal)))
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.GetCustomAttribute<CompilerGeneratedAttribute>() is null)
            .Where(t => ScopeTakingPorts(t).Any());

    private static IEnumerable<Type> ScopeTakingPorts(Type type) =>
        type.GetInterfaces().Where(i => i.GetMethods().Any(m => m.GetParameters().Any(p => Mentions(p.ParameterType, ScopeType))));

    private static IEnumerable<string> UnitOfWorkDependencies(Type type)
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        var held = new List<Type>();
        for (var current = type; current is not null && current != typeof(object); current = current.BaseType)
        {
            held.AddRange(current.GetConstructors(all).SelectMany(c => c.GetParameters().Select(p => p.ParameterType)));
            held.AddRange(current.GetFields(all).Select(f => f.FieldType));
        }

        return held.SelectMany(NamesIn).Where(UnitOfWorkTypes.Contains).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
    }

    private static bool Mentions(Type type, string name) => NamesIn(type).Contains(name, StringComparer.Ordinal);

    // The type's own name and those of its element and generic arguments.
    private static IEnumerable<string> NamesIn(Type type)
    {
        if (type.HasElementType && type.GetElementType() is { } element)
        {
            return NamesIn(element);
        }

        return type.IsGenericType ? type.GetGenericArguments().SelectMany(NamesIn).Append(type.Name) : [type.Name];
    }
}
