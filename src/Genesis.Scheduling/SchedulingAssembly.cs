using System.Reflection;

namespace Genesis.Scheduling;

/// <summary>Marker that identifies the Genesis.Scheduling assembly for architecture tests.</summary>
public static class SchedulingAssembly
{
    public static Assembly Assembly => typeof(SchedulingAssembly).Assembly;
}
