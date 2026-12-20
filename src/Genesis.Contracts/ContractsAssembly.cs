using System.Reflection;

namespace Genesis.Contracts;

/// <summary>Marker that identifies the Genesis.Contracts assembly for architecture tests.</summary>
public static class ContractsAssembly
{
    public static Assembly Assembly => typeof(ContractsAssembly).Assembly;
}
