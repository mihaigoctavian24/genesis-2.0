using FsCheck.Xunit;
using Genesis.Scheduling.Tests.Generators;

namespace Genesis.Scheduling.Tests.Infrastructure;

/// <summary>An FsCheck property whose case count follows GENESIS_PROPERTY_ITERATIONS and that knows the mask, component, calendar and time generators.</summary>
[AttributeUsage(AttributeTargets.Method)]
#pragma warning disable xUnit3003 // FsCheck's PropertyAttribute offers no source-information constructor to forward to.
public sealed class GenesisPropertyAttribute : PropertyAttribute
#pragma warning restore xUnit3003
{
    public GenesisPropertyAttribute()
    {
        MaxTest = Iterations.Resolve();
        Arbitrary = [typeof(MaskArbitraries), typeof(ComponentArbitraries), typeof(CalendarArbitraries), typeof(TimeArbitraries), typeof(RuleArbitraries)];
    }
}
