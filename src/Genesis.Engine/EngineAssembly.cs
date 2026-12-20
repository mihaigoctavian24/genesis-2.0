using System.Reflection;

namespace Genesis.Engine;

/// <summary>Marker that identifies the Genesis.Engine assembly for architecture tests.</summary>
public static class EngineAssembly
{
    public static Assembly Assembly => typeof(EngineAssembly).Assembly;
}
