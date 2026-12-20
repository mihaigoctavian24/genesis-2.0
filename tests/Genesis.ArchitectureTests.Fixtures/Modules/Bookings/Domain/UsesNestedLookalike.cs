using Genesis.ArchitectureTests.Fixtures.Modules.Spaces.Domain.Spaces.Public;

namespace Genesis.ArchitectureTests.Fixtures.Modules.Bookings.Domain;

/// <summary>Planted violation: a namespace that only looks like Spaces.Public.</summary>
public class UsesNestedLookalike
{
    public NestedLookalike? Target { get; set; }
}
