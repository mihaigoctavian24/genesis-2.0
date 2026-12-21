using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

namespace Genesis.ArchitectureTests.Rules;

/// <summary>
/// The other direction of the semester-lock rule (ADR-0014, D-26): every public method of the application services under
/// a namespace that writes (it reaches <c>DbContext.SaveChanges[Async]</c> or <c>IUnitOfWorkScope.CommitAsync</c>) also
/// reaches <c>SemesterLock.AcquireAsync</c> or <c>SemesterLock.AddTo</c>, directly or through a helper such as
/// <c>StructuralGuard.LockAndCheckAsync</c>. A write that does not target an existing semester (creating a year, a new
/// semester, a time grid) is listed as an exemption with its reason.
/// <para>
/// The scan reads IL: it follows calls, delegate creations and the <c>MoveNext</c> of async state machines, within the
/// assembly under test. It proves that the lock is reached on some path of the method, not that it comes before the
/// write; the database tests prove the order on the routes they drive.
/// </para>
/// </summary>
internal static class SemesterLockCoverageRule
{
    private static readonly Dictionary<short, OpCode> OpCodesByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)!)
        .ToDictionary(o => o.Value);

    /// <summary>
    /// The public write methods of the types under <paramref name="namespacePrefix"/> that never reach the semester lock,
    /// as <c>Type.Method</c>, except those named in <paramref name="exempt"/>.
    /// </summary>
    public static IReadOnlyList<string> Check(Assembly assembly, string namespacePrefix, IReadOnlySet<string> exempt)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentNullException.ThrowIfNull(exempt);

        var violations = new List<string>();
        foreach (var (name, method) in PublicMethods(assembly, namespacePrefix))
        {
            var reached = Reach(assembly, method);
            if (reached.Writes && !reached.Locks && !exempt.Contains(name))
            {
                violations.Add(name);
            }
        }

        return [.. violations.Order(StringComparer.Ordinal)];
    }

    /// <summary>The public write methods under <paramref name="namespacePrefix"/>, as <c>Type.Method</c>, whether they lock or not.</summary>
    public static IReadOnlyList<string> Writers(Assembly assembly, string namespacePrefix)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        return [.. PublicMethods(assembly, namespacePrefix).Where(m => Reach(assembly, m.Method).Writes).Select(m => m.Name).Order(StringComparer.Ordinal)];
    }

    private static IEnumerable<(string Name, MethodInfo Method)> PublicMethods(Assembly assembly, string namespacePrefix) =>
        assembly.GetTypes()
            .Where(t => t.Namespace is { } ns && (ns == namespacePrefix || ns.StartsWith(namespacePrefix + ".", StringComparison.Ordinal)))
            .Where(t => t.IsClass && !t.IsNested && t.GetCustomAttribute<CompilerGeneratedAttribute>() is null)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Where(m => !m.IsSpecialName && !m.IsAbstract)
                .Select(m => ($"{t.Name}.{m.Name}", m)));

    private static (bool Writes, bool Locks) Reach(Assembly assembly, MethodBase start)
    {
        var writes = false;
        var locks = false;
        var visited = new HashSet<MethodBase>();
        var pending = new Stack<MethodBase>();
        pending.Push(start);
        while (pending.Count > 0)
        {
            var method = pending.Pop();
            if (!visited.Add(method))
            {
                continue;
            }

            if (method.GetCustomAttribute<StateMachineAttribute>() is { } machine
                && machine.StateMachineType.GetMethod("MoveNext", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public) is { } moveNext)
            {
                pending.Push(moveNext);
            }

            foreach (var callee in Callees(method))
            {
                writes |= IsWrite(callee);
                locks |= IsLock(callee);
                if (callee.Module == assembly.ManifestModule)
                {
                    pending.Push(Definition(callee));
                }
            }
        }

        return (writes, locks);
    }

    private static bool IsWrite(MethodBase method) =>
        (method.Name is "SaveChangesAsync" or "SaveChanges" && DerivesFrom(method.DeclaringType, "DbContext"))
        || (method.Name == "CommitAsync" && method.DeclaringType?.Name == "IUnitOfWorkScope");

    private static bool IsLock(MethodBase method) =>
        method.Name is "AcquireAsync" or "AddTo" && method.DeclaringType?.Name == "SemesterLock";

    private static bool DerivesFrom(Type? type, string name)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.Name == name)
            {
                return true;
            }
        }

        return false;
    }

    // The method as declared (not a generic instantiation), so a body is visited once.
    private static MethodBase Definition(MethodBase method)
    {
        try
        {
            return method.Module.ResolveMethod(method.MetadataToken) ?? method;
        }
        catch (ArgumentException)
        {
            return method;
        }
    }

    // The methods a body calls or turns into a delegate (call, callvirt, newobj, ldftn, ldvirtftn).
    private static IEnumerable<MethodBase> Callees(MethodBase method)
    {
        var il = method.GetMethodBody()?.GetILAsByteArray();
        if (il is null)
        {
            yield break;
        }

        var typeArguments = method.DeclaringType is { IsGenericType: true } declaring ? declaring.GetGenericArguments() : null;
        var methodArguments = method is { IsGenericMethod: true } ? method.GetGenericArguments() : null;
        var position = 0;
        while (position < il.Length)
        {
            OpCode code;
            if (il[position] == 0xFE)
            {
                code = OpCodesByValue[unchecked((short)(0xFE00 | il[position + 1]))];
                position += 2;
            }
            else
            {
                code = OpCodesByValue[il[position]];
                position++;
            }

            if (code.OperandType == OperandType.InlineMethod)
            {
                var token = BitConverter.ToInt32(il, position);
                MethodBase? callee = null;
                try
                {
                    callee = method.Module.ResolveMethod(token, typeArguments, methodArguments);
                }
                catch (ArgumentException)
                {
                }
                catch (TypeLoadException)
                {
                }

                if (callee is not null)
                {
                    yield return callee;
                }
            }

            position += OperandSize(code, il, position);
        }
    }

    private static int OperandSize(OpCode code, byte[] il, int position) => code.OperandType switch
    {
        OperandType.InlineNone => 0,
        OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
        OperandType.InlineVar => 2,
        OperandType.InlineI8 or OperandType.InlineR => 8,
        OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(il, position)),
        _ => 4,
    };
}
