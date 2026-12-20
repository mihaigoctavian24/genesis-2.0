using System.Reflection;

namespace Genesis.ArchitectureTests.Rules;

/// <summary>Public signatures of an assembly must not mention types from forbidden namespaces.</summary>
internal static class SignatureRule
{
    private const BindingFlags Members =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    public static IReadOnlyList<string> Check(Assembly assembly, params string[] forbiddenPrefixes)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        var hits = new List<string>();
        foreach (var type in assembly.GetExportedTypes())
        {
            foreach (var used in SignatureTypes(type))
            {
                if (IsForbidden(used, forbiddenPrefixes))
                {
                    hits.Add(type.FullName + " exposes " + used.FullName);
                }
            }
        }

        return hits;
    }

    private static IEnumerable<Type> SignatureTypes(Type type)
    {
        var all = new List<Type>();
        if (type.BaseType is not null)
        {
            all.Add(type.BaseType);
        }

        all.AddRange(type.GetInterfaces());
        foreach (var member in type.GetMembers(Members))
        {
            switch (member)
            {
                case PropertyInfo p:
                    all.Add(p.PropertyType);
                    break;
                case FieldInfo f when f.IsPublic || f.IsFamily:
                    all.Add(f.FieldType);
                    break;
                case MethodBase m when m.IsPublic || m.IsFamily:
                    if (m is MethodInfo mi)
                    {
                        all.Add(mi.ReturnType);
                    }

                    all.AddRange(m.GetParameters().Select(p => p.ParameterType));
                    break;
                default:
                    break;
            }
        }

        return all.SelectMany(Flatten);
    }

    private static IEnumerable<Type> Flatten(Type type)
    {
        yield return type;
        if (type.HasElementType && type.GetElementType() is { } element)
        {
            foreach (var t in Flatten(element))
            {
                yield return t;
            }
        }

        if (type.IsGenericType)
        {
            foreach (var arg in type.GetGenericArguments())
            {
                foreach (var t in Flatten(arg))
                {
                    yield return t;
                }
            }
        }
    }

    private static bool IsForbidden(Type type, string[] prefixes) =>
        type.Namespace is { } ns && prefixes.Any(p => ns.StartsWith(p, StringComparison.Ordinal));
}
