using Genesis.ArchitectureTests.Fixtures.Modules.Spaces.Public;

namespace Genesis.ArchitectureTests.Fixtures.Modules.Bookings.Domain;

/// <summary>Legal: Bookings may call Spaces (allowed same-level edge) through its Public namespace.</summary>
public class UsesSpacesPublic
{
    public SpaceInfo? Target { get; set; }
}
